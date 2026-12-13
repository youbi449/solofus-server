using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using SpellBuffType = Stump.Server.WorldServer.Game.Spells.Semantics.BuffType;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerPlanner
    {
        private const int MinimumPositiveScore = 1;
        private const double UtilityMustBeatDamageBy = 10d;
        internal const int MaximumGeneratedCandidates = 48;
        internal const int MaximumCandidatesPerSpell = 8;
        internal const int MaximumScannedCandidatesPerSpell = 12;
        internal const int CandidateGenerationBudgetMs = 100;
        private readonly SpecialSpellRuleRegistry m_specialRules;
        private readonly AdventurerAiLabRuntimeProfile m_aiLabProfile;
        private readonly AdventurerUtilityPayoffEvaluator m_utilityPayoff;
        private readonly AdventurerTeamCandidateEvaluator m_teamSynergy;
        private readonly AdventurerAlliedPortalCandidateSource m_alliedPortalCandidates;

        public AdventurerPlanner()
            : this(SpecialSpellRuleRegistry.Instance)
        {
        }

        public AdventurerPlanner(SpecialSpellRuleRegistry specialRules)
            : this(specialRules, AdventurerAiLabRuntimeProfile.Instance)
        {
        }

        public AdventurerPlanner(SpecialSpellRuleRegistry specialRules, AdventurerAiLabRuntimeProfile aiLabProfile)
        {
            m_specialRules = specialRules ?? SpecialSpellRuleRegistry.Instance;
            m_aiLabProfile = aiLabProfile ?? new AdventurerAiLabRuntimeProfile(null);
            m_utilityPayoff = AdventurerUtilityPayoffEvaluator.Instance;
            m_teamSynergy = new AdventurerTeamCandidateEvaluator();
            m_alliedPortalCandidates = new AdventurerAlliedPortalCandidateSource();
        }

        public AdventurerCandidate Choose(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            bool requireReliableChainCandidate = false,
            IAdventurerBreedPolicy breedPolicy = null)
        {
            if (ctx?.Breed == PlayableBreedEnum.Eliotrope
                && ctx.Trace?.HasMarker(AdventurerDecisionMarker.EliotropePortalSafetyClosed) == true)
            {
                return null;
            }

            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx != null ? ctx.Breed : 0);
            return ChooseBest(ctx, role, GenerateCandidates(ctx, actions, breedPolicy).ToList(), requireReliableChainCandidate, breedPolicy);
        }

        public AdventurerCandidate ChooseSummon(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            IAdventurerBreedPolicy breedPolicy = null)
        {
            if (ctx?.Fighter == null || actions == null || ctx.Fighter.AP <= 0)
                return null;

            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var summons = GenerateCandidates(ctx, actions, breedPolicy)
                .Where(candidate => candidate != null
                    && candidate.IsSummon
                    && !candidate.IsRejected
                    && candidate.ApCost <= ctx.Fighter.AP)
                .ToList();

            return ChooseBest(ctx, role, summons, false, breedPolicy);
        }

        public static bool NeedsEnemyEngagement(AdventurerContext ctx)
        {
            if (ctx?.Enemies == null)
                return false;

            var alive = ctx.Enemies.Where(entry => entry != null && entry.IsAlive()).ToList();
            return alive.Count > 0 && alive.All(entry => entry.LifePoints >= entry.MaxLifePoints);
        }

        public static bool PrioritizesDirectDamage(AdventurerCombatRole role)
        {
            return role == AdventurerCombatRole.MeleeBruiser
                || role == AdventurerCombatRole.RangedDamage
                || role == AdventurerCombatRole.DamageDealer
                || role == AdventurerCombatRole.Tank;
        }

        public AdventurerCandidate ChooseEngagementFallback(AdventurerContext ctx, AdventurerActions actions, AdventurerCombatRole role)
        {
            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx != null ? ctx.Breed : 0);
            var damageCandidates = GenerateCandidates(ctx, actions, breedPolicy)
                .Where(candidate => candidate != null
                    && !candidate.IsRejected
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0)
                .ToList();

            return ChooseBest(ctx, role, damageCandidates, false, breedPolicy);
        }

        public bool HasReachableDamage(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx == null || actions == null)
                return false;

            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            return GenerateCandidates(ctx, actions, breedPolicy)
                .Any(candidate => candidate != null
                    && !candidate.IsRejected
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0);
        }

        public bool HasImmediatelyReachableDamage(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx == null || actions == null)
                return false;

            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            return GenerateCandidates(ctx, actions, breedPolicy)
                .Any(candidate => candidate != null
                    && !candidate.IsRejected
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0
                    && candidate.MovementCost == 0);
        }

        public AdventurerCandidate ChooseResidualDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            IAdventurerBreedPolicy breedPolicy = null)
        {
            if (ctx?.Fighter == null || actions == null)
                return null;

            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var allowResidualMove = actions.HasLowProgressionSpellbook();

            return GenerateCandidates(ctx, actions, breedPolicy)
                .Where(candidate => candidate != null
                    && !candidate.IsRejected
                    && candidate.ApCost <= ctx.Fighter.AP
                    && IsAllowedResidualDamageCandidate(ctx, candidate, allowResidualMove)
                    && m_specialRules.Allows(ctx, candidate))
                .Select(candidate =>
                {
                    if (candidate.EstimatedDamage > 0)
                        candidate.IsDamage = true;

                    ScoreCandidate(ctx, role, candidate, breedPolicy);
                    return candidate;
                })
                .OrderByDescending(candidate => candidate.Score)
                .ThenByDescending(candidate => candidate.EstimatedDamage * Math.Max(1, candidate.AreaDamageEnemyCount))
                .ThenBy(candidate => candidate.MovementCost)
                .ThenBy(candidate => candidate.SpellId)
                .ThenBy(candidate => candidate.CastCellId)
                .FirstOrDefault();
        }

        public AdventurerCandidate ChooseResidualSemanticAction(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            Func<AdventurerCandidate, bool> filter = null,
            IAdventurerBreedPolicy breedPolicy = null)
        {
            if (ctx?.Fighter == null || actions == null || ctx.Fighter.AP <= 0)
                return null;

            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var candidates = GenerateCandidates(ctx, actions, breedPolicy)
                .Where(candidate => IsResidualSemanticCandidateEligible(candidate, ctx.Fighter.AP)
                    && (filter == null || filter(candidate)))
                .ToList();

            return ChooseBest(ctx, role, candidates, false, breedPolicy);
        }

        internal static bool IsResidualSemanticCandidateEligible(AdventurerCandidate candidate, int availableAp)
        {
            return candidate != null
                && !candidate.IsRejected
                && candidate.ApCost <= availableAp
                && candidate.MovementCost == 0;
        }

        private static bool IsAllowedResidualDamageCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            bool allowResidualMove)
        {
            if (candidate == null || candidate.EstimatedDamage <= 0)
                return false;

            if (allowResidualMove)
            {
                return candidate.IsDamage;
            }

            return candidate.MovementCost == 0
                && IsResidualOffensiveCandidate(candidate);
        }

        private static bool IsResidualOffensiveCandidate(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.EstimatedDamage > 0
                && (candidate.IsDamage
                    || candidate.IsControl
                    || candidate.IsDebuff
                    || candidate.Semantic != null && candidate.Semantic.TargetsEnemies);
        }

        public AdventurerCandidate ChooseBest(
            AdventurerContext ctx,
            AdventurerCombatRole role,
            IEnumerable<AdventurerCandidate> candidates,
            bool requireReliableChainCandidate = false,
            IAdventurerBreedPolicy breedPolicy = null)
        {
            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx != null ? ctx.Breed : 0);
            return RankCandidates(ctx, role, candidates, requireReliableChainCandidate, breedPolicy)
                .FirstOrDefault();
        }

        public AdventurerTurnPlan BuildTurnPlan(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCombatRole role,
            IAdventurerBreedPolicy breedPolicy = null,
            ISet<int> excludedSpells = null,
            Func<bool> planningExpired = null,
            IEnumerable<AdventurerCandidate> proposedCandidates = null,
            bool proposalsOnly = false)
        {
            if (ctx?.Fighter == null || actions == null)
                return null;

            if (planningExpired != null && planningExpired())
                return null;

            // Two-turn macro-plan bookkeeping: expire stale intents first so
            // this turn's scoring only sees live plans.
            GetTwoTurnCoordinator(ctx)?.NotifyRound(
                ctx.Fighter?.Fight?.TimeLine?.RoundNumber ?? 0);

            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);
            var proposals = (proposedCandidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToList();
            var generated = proposalsOnly
                ? new List<AdventurerCandidate>()
                : GenerateCandidates(ctx, actions, breedPolicy, planningExpired).ToList();
            foreach (var proposal in proposals)
            {
                actions.PopulateCandidateFacts(proposal);
                if (proposal.SpellId > 0
                    && proposal.CastCell != null
                    && !actions.CanCastByHistory(proposal.SpellId, proposal.CastCell))
                {
                    proposal.RejectionReason = "spell history/cooldown blocks cast";
                }

                if (!proposal.IsRejected)
                {
                    string proposalRejection;
                    if (!actions.CanExecutePlannedCandidate(proposal, out proposalRejection))
                        proposal.RejectionReason = proposalRejection ?? "proposal is no longer legal";
                }

                if (!proposal.IsRejected)
                    AdventurerTacticalZoneEvaluator.Evaluate(ctx, proposal);
            }

            var rawCandidates = generated.Concat(proposals).ToList();
            if (planningExpired != null && planningExpired())
                return null;

            var turnPlanner = new AdventurerTurnPlanner();
            IReadOnlyList<AdventurerCandidate> candidates;
            AdventurerTurnPlan plan;
            var wholeTurnAdvisor = AdventurerMechanicRegistry.Instance.Resolve(ctx.Breed)
                as IWholeTurnMechanicAdvisor;
            var selectiveWholeTurnAdvisor = wholeTurnAdvisor as ISelectiveWholeTurnMechanicAdvisor;
            var mechanicProposals = wholeTurnAdvisor == null
                ? new List<AdventurerCandidate>()
                : selectiveWholeTurnAdvisor == null
                    ? proposals
                    : proposals.Where(selectiveWholeTurnAdvisor.IsWholeTurnProposal).ToList();
            if (!proposalsOnly && mechanicProposals.Count > 0 && wholeTurnAdvisor != null)
            {
                var simplePool = generated;
                if (selectiveWholeTurnAdvisor != null)
                {
                    var commonProposals = proposals
                        .Where(candidate => !selectiveWholeTurnAdvisor.IsWholeTurnProposal(candidate));
                    simplePool = generated
                        .Concat(commonProposals)
                        .GroupBy(candidate => new
                        {
                            candidate.SpellId,
                            TargetId = candidate.Target != null ? candidate.Target.Id : candidate.TargetId,
                            candidate.CastCellId,
                            MoveCellId = candidate.MoveCell != null ? candidate.MoveCell.Id : (short)-1
                        })
                        .Select(group => group
                            .OrderBy(candidate => candidate.IsRejected)
                            .ThenByDescending(candidate => !string.IsNullOrEmpty(candidate.IntentSource))
                            .ThenByDescending(candidate => candidate.IsDamage)
                            .First())
                        .ToList();
                }

                var simpleCandidates = RankCandidates(
                    ctx,
                    role,
                    simplePool,
                    false,
                    breedPolicy,
                    excludedSpells,
                    planningExpired);
                var mechanicCandidates = RankCandidates(
                    ctx,
                    role,
                    mechanicProposals,
                    false,
                    breedPolicy,
                    excludedSpells,
                    planningExpired,
                    preserveAtomicWholeTurnSetups: true);
                candidates = simpleCandidates
                    .Concat(mechanicCandidates)
                    .Distinct()
                    .ToArray();
                plan = BuildComparedTurnPlan(
                    ctx,
                    simpleCandidates,
                    mechanicCandidates,
                    ctx.Fighter.AP,
                    ctx.Fighter.MP,
                    turnPlanner,
                    GetCastsBySpellThisTurn(ctx),
                    GetCastsByTargetThisTurn(ctx),
                    planningExpired,
                    preferSummonBeforeDamage: role == AdventurerCombatRole.Summoner);
            }
            else
            {
                // Most mechanic modules only contribute intentions. They stay
                // in the common pool so a setup cannot execute ahead of a
                // lethal legal hit.
                generated = rawCandidates
                    .GroupBy(candidate => new
                    {
                        candidate.SpellId,
                        TargetId = candidate.Target != null ? candidate.Target.Id : candidate.TargetId,
                        CastCellId = candidate.CastCellId,
                        MoveCellId = candidate.MoveCell != null ? candidate.MoveCell.Id : (short)-1
                    })
                    .Select(group => group
                        .OrderBy(candidate => candidate.IsRejected)
                        .ThenByDescending(candidate => !string.IsNullOrEmpty(candidate.IntentSource))
                        .ThenByDescending(candidate => candidate.IsDamage)
                        .First())
                    .ToList();
                candidates = RankCandidates(
                    ctx,
                    role,
                    generated,
                    false,
                    breedPolicy,
                    excludedSpells,
                    planningExpired);
                plan = turnPlanner.BuildPlan(
                    candidates,
                    ctx.Fighter.AP,
                    ctx.Fighter.MP,
                    GetCastsBySpellThisTurn(ctx),
                    GetCastsByTargetThisTurn(ctx),
                    planningExpired,
                    preferSummonBeforeDamage: role == AdventurerCombatRole.Summoner);
            }
            ctx.Trace?.RecordSpellRejections(rawCandidates);
            ctx.Trace?.Info(
                "RuntimePhase",
                $"turn_search_nodes={turnPlanner.LastExploredNodeCount} search_truncated={turnPlanner.LastSearchTruncated}");
            if (planningExpired != null && planningExpired())
                return null;

            if (plan != null)
            {
                // Expectimax light applies to every finished plan, whatever
                // branch produced it (whole-turn advisor comparison or plain
                // ranking). The pass only reorders inside the plan and scores
                // it net of the enemy answer.
                plan = ApplyExpectimaxToPlan(ctx, plan);
                return plan.HasMovement ? plan : plan.WithFinalPositioning();
            }

            TraceNoActionablePlan(ctx, rawCandidates, candidates);
            return new AdventurerTurnPlan(
                    null,
                    Enumerable.Empty<AdventurerCandidate>(),
                    0,
                    0,
                    0d,
                    shouldPositionAtEnd: true);
        }

        private static IDictionary<int, int> GetCastsBySpellThisTurn(AdventurerContext ctx)
        {
            // Seed the turn planner with the casts already done this round so a
            // multi-cast plan cannot exceed the per-turn / per-target limits
            // when combined with earlier replans of the same turn.
            var result = new Dictionary<int, int>();
            var fighter = ctx?.Fighter;
            var history = fighter?.SpellHistory;
            if (fighter?.Fight == null || history == null)
                return result;

            var round = fighter.Fight.TimeLine.RoundNumber;
            foreach (var entry in history.GetEntries(entry => entry != null
                && entry.CastRound == round
                && entry.Spell != null))
            {
                var spellId = (int)entry.Spell.SpellId;
                int count;
                result.TryGetValue(spellId, out count);
                result[spellId] = count + 1;
            }

            return result;
        }

        private static IDictionary<string, int> GetCastsByTargetThisTurn(AdventurerContext ctx)
        {
            var result = new Dictionary<string, int>();
            var fighter = ctx?.Fighter;
            var history = fighter?.SpellHistory;
            if (fighter?.Fight == null || history == null)
                return result;

            var round = fighter.Fight.TimeLine.RoundNumber;
            foreach (var entry in history.GetEntries(entry => entry != null
                && entry.CastRound == round
                && entry.Spell != null
                && entry.Target != null))
            {
                var key = AdventurerTurnPlanner.BuildTargetCastKey(
                    (int)entry.Spell.SpellId,
                    entry.Target.Id,
                    entry.Target.Cell != null ? entry.Target.Cell.Id : (short)0);
                int count;
                result.TryGetValue(key, out count);
                result[key] = count + 1;
            }

            return result;
        }

        private static void TraceNoActionablePlan(
            AdventurerContext ctx,
            List<AdventurerCandidate> generated,
            IReadOnlyList<AdventurerCandidate> ranked)
        {
            // Without this, a positioning-only turn is a black box: the trace
            // showed the symptom but never why every candidate was refused.
            if (ctx?.Trace == null || generated == null)
                return;

            var rejected = generated
                .Where(candidate => candidate != null && candidate.IsRejected)
                .ToList();
            var topRejections = rejected
                .GroupBy(candidate => candidate.RejectionReason ?? "unknown")
                .OrderByDescending(group => group.Count())
                .Take(5)
                .Select(group => $"{group.Key} x{group.Count()}[{string.Join(",", group.Select(candidate => candidate.SpellId).Distinct().Take(4))}]")
                .ToList();
            var unscored = generated.Count(candidate => candidate != null && !candidate.IsRejected)
                - (ranked != null ? ranked.Count : 0);

            var unrankedDirect = generated
                .Where(candidate => candidate != null
                    && !candidate.IsRejected
                    && candidate.IsDamage
                    && (ranked == null || !ranked.Contains(candidate)))
                .OrderByDescending(candidate => candidate.EstimatedDamage)
                .Take(3)
                .Select(candidate => string.Format(
                    "spell#{0} score={1:0.0} damage={2} ap={3} moveCost={5} moveCell={6} movementScore={7:0.0} utility={8:0.0} mechanic={9:0.0} priority={4} reason={10}",
                    candidate.SpellId,
                    candidate.Score,
                    candidate.EstimatedDamage,
                    candidate.ApCost,
                    candidate.Priority,
                    candidate.MovementCost,
                    candidate.MoveCell != null ? candidate.MoveCell.Id : -1,
                    candidate.MovementScore,
                    candidate.UtilityPayoffScore,
                    candidate.MechanicPayoffScore,
                    candidate.Reason ?? candidate.MovementReason ?? "none"))
                .ToList();

            ctx.Trace.Info(
                "TurnPlan",
                $"no actionable plan: generated={generated.Count} ranked={(ranked != null ? ranked.Count : 0)} "
                + $"rejected={rejected.Count} unscored={Math.Max(0, unscored)}"
                + (topRejections.Count > 0 ? " top=" + string.Join(" | ", topRejections) : string.Empty)
                + (unrankedDirect.Count > 0 ? " unranked_direct=" + string.Join(" | ", unrankedDirect) : string.Empty));
        }

        public IReadOnlyList<AdventurerCandidate> RankCandidates(
            AdventurerContext ctx,
            AdventurerCombatRole role,
            IEnumerable<AdventurerCandidate> candidates,
            bool requireReliableChainCandidate = false,
            IAdventurerBreedPolicy breedPolicy = null,
            ISet<int> excludedSpells = null,
            Func<bool> planningExpired = null,
            bool preserveAtomicWholeTurnSetups = false)
        {
            breedPolicy = breedPolicy ?? AdventurerBreedPolicyRegistry.Instance.Resolve(ctx != null ? ctx.Breed : 0);
            var pool = ApplyEngagementDamageFilter(ctx, candidates);
            var scored = new List<AdventurerCandidate>();
            foreach (var candidate in pool)
            {
                if (planningExpired != null && planningExpired())
                    break;

                if (candidate == null || candidate.IsRejected)
                    continue;

                if (candidate.IsPortalRouted
                    && TryRejectByBreedPolicy(ctx, candidate, breedPolicy))
                    continue;

                if (excludedSpells != null && candidate.SpellId > 0 && excludedSpells.Contains(candidate.SpellId))
                {
                    candidate.RejectionReason = "refused at runtime this turn";
                    continue;
                }

                if ((requireReliableChainCandidate || candidate.IsSetup) && !IsReliableChainCandidate(candidate))
                {
                    candidate.RejectionReason = "not reliable after another action";
                    continue;
                }

                if (candidate.IsSetup && !candidate.IsSummon && candidate.FollowUpScore <= 0d)
                {
                    candidate.RejectionReason = "setup has no concrete follow-up";
                    continue;
                }

                if (!m_specialRules.Allows(ctx, candidate))
                {
                    candidate.RejectionReason = "special rule rejected";
                    continue;
                }

                ScoreCandidate(ctx, role, candidate, breedPolicy);
                var preserveAtomicSetup = preserveAtomicWholeTurnSetups
                    && IsAtomicWholeTurnSetup(candidate);
                // Keep a movement-bound attack available for the second pass.
                // Its safety score can be strongly negative while it is still
                // the only legal way to deal damage from the current cell.
                if (candidate.Score >= MinimumPositiveScore
                    || IsPotentialRequiredMoveAttack(candidate)
                    || preserveAtomicSetup)
                    scored.Add(candidate);
            }

            if (planningExpired != null && planningExpired())
                return scored;

            var rankedCandidatePolicy = breedPolicy as IAdventurerRankedCandidatePolicy;
            if (rankedCandidatePolicy != null)
                scored = rankedCandidatePolicy.ApplyRankedCandidatePolicy(ctx, scored).ToList();

            scored = ApplyDominantElementDamagePreference(ctx, scored);
            var hasImmediateDamage = scored.Any(candidate => candidate != null
                && !candidate.IsRejected
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0
                && candidate.MovementCost == 0);
            foreach (var candidate in scored.Where(candidate =>
                ShouldPromoteRequiredMoveAttack(candidate, hasImmediateDamage)))
            {
                candidate.Score = Math.Max(
                    candidate.Score,
                    RequiredMoveAttackMinimumScore(candidate));
                candidate.Reason = "required attack after movement";
            }
            scored = scored
                .Where(candidate => candidate != null
                    && !candidate.IsRejected
                    && (candidate.Score >= MinimumPositiveScore
                        || preserveAtomicWholeTurnSetups && IsAtomicWholeTurnSetup(candidate)))
                .ToList();
            scored = ApplyUtilityDamageGate(ctx, scored);
            scored = ApplyLegalEnemyTargetPreference(ctx, scored).ToList();

            return scored
                .OrderByDescending(candidate => AdventurerTurnPlanner.PriorityRank(candidate.Priority))
                .ThenByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.SpellId)
                .ThenBy(candidate => candidate.CastCellId)
                .ToArray();
        }

        public IReadOnlyList<AdventurerCandidate> EvaluateWholeTurnMechanicProposals(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> proposals,
            AdventurerTurnPlan bestSimplePlan)
        {
            var pool = (proposals ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToList();
            var advisor = AdventurerMechanicRegistry.Instance.Resolve(ctx != null ? ctx.Breed : 0)
                as IWholeTurnMechanicAdvisor;
            if (advisor == null)
                return pool;

            return pool
                .Where(candidate => advisor.ShouldUseWholeTurnProposal(candidate, bestSimplePlan))
                .ToArray();
        }

        public AdventurerTurnPlan BuildComparedTurnPlan(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> rankedSimpleCandidates,
            IEnumerable<AdventurerCandidate> rankedMechanicProposals,
            int availableAp,
            int availableMp,
            IDictionary<int, int> initialCastsBySpell = null,
            IDictionary<string, int> initialCastsByTarget = null,
            Func<bool> planningExpired = null)
        {
            return BuildComparedTurnPlan(
                ctx,
                rankedSimpleCandidates,
                rankedMechanicProposals,
                availableAp,
                availableMp,
                new AdventurerTurnPlanner(),
                initialCastsBySpell,
                initialCastsByTarget,
                planningExpired);
        }

        private AdventurerTurnPlan BuildComparedTurnPlan(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> rankedSimpleCandidates,
            IEnumerable<AdventurerCandidate> rankedMechanicProposals,
            int availableAp,
            int availableMp,
            AdventurerTurnPlanner turnPlanner,
            IDictionary<int, int> initialCastsBySpell,
            IDictionary<string, int> initialCastsByTarget,
            Func<bool> planningExpired,
            bool preferSummonBeforeDamage = false)
        {
            var simpleCandidates = (rankedSimpleCandidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToArray();
            var bestSimplePlan = turnPlanner.BuildPlan(
                simpleCandidates,
                availableAp,
                availableMp,
                initialCastsBySpell,
                initialCastsByTarget,
                planningExpired,
                preferSummonBeforeDamage);
            var keptProposals = EvaluateWholeTurnMechanicProposals(
                ctx,
                rankedMechanicProposals,
                bestSimplePlan);
            if (keptProposals.Count == 0)
                return ApplyExpectimaxToPlan(ctx, bestSimplePlan);

            // A whole-turn advisor has already compared its verified mechanic
            // with the simple plan. Keep the accepted proposal atomic so a
            // direct action cannot replace or get appended to its live-state
            // sequence. The next action is chosen after the real fight state
            // is refreshed.
            var mechanicPlan = turnPlanner.BuildPlan(
                keptProposals,
                availableAp,
                availableMp,
                initialCastsBySpell,
                initialCastsByTarget,
                planningExpired,
                preferSummonBeforeDamage);
            return ApplyExpectimaxToPlan(ctx, mechanicPlan ?? bestSimplePlan);
        }

        /// <summary>
        /// Expectimax light pass: re-rank the plan's actions by net value
        /// (gain minus expected enemy answer) so an exposed plan loses to a
        /// safer equivalent one. The pass only reorders within the already
        /// chosen plan and annotates the trace; it can never invalidate a
        /// lethal plan (a kill faces a discounted answer by construction).
        /// </summary>
        private static AdventurerTurnPlan ApplyExpectimaxToPlan(
            AdventurerContext ctx,
            AdventurerTurnPlan plan)
        {
            if (plan == null || !plan.HasActions || ctx?.Fighter == null)
                return plan;

            var postPlanCell = plan.MoveCell ?? ctx.Fighter.Cell;
            if (postPlanCell == null)
                return plan;

            var damageToEnemies = plan.Actions
                .Where(action => action != null && action.IsDamage)
                .Sum(action => (double)Math.Max(0, action.EstimatedDamage));
            var killedAnyTarget = plan.Actions.Any(action => action != null
                && action.IsDamage
                && action.Target != null
                && action.EstimatedDamage >= action.Target.LifePoints);

            var answerDamage = ExpectimaxEvaluator.ExpectedAnswerDamage(
                ctx,
                postPlanCell,
                damageToEnemies,
                killedAnyTarget);

            // Diagnostic (temporary): proves whether the expecti ply runs and
            // what it projects. Removed once the A/B validation is done.
            ctx.Trace?.Info(
                "Expectimax",
                $"probe plan={plan.Score:0.0} cell={postPlanCell.Id} dmg={damageToEnemies:0.0} killed={killedAnyTarget} answer={answerDamage:0.0}");

            if (answerDamage <= 0d)
                return plan;

            var lifePool = ctx.Fighter.LifePoints + ctx.Fighter.Stats.Shield.TotalSafe;
            var netScore = ExpectimaxEvaluator.NetScore(plan.Score, answerDamage, lifePool);
            var penalty = plan.Score - netScore;
            if (penalty <= 0.001d)
                return plan;

            // Expectimax adjusts the plan SCORE only. The action order itself
            // is never touched: the plan order carries runtime dependencies
            // (Zobal mask before attack, setup before payoff) that a safety-
            // oriented reorder cannot see — reordering them breaks class
            // contracts (ZOBAL_ATTACK_WITHOUT_MASK was reproduced exactly
            // this way during validation).
            var annotated = new AdventurerTurnPlan(
                plan.MoveCell,
                plan.Actions,
                plan.PlannedApCost,
                plan.PlannedMpCost,
                netScore,
                shouldPositionAtEnd: plan.ShouldPositionAtEnd,
                estimatedDamage: plan.EstimatedDamage,
                searchTruncated: plan.SearchTruncated);
            ctx.Trace?.Info(
                "Expectimax",
                $"answer={answerDamage:0.0} penalty={penalty:0.0} net={netScore:0.0} killed={killedAnyTarget}");
            return annotated;
        }

        internal static bool TryRejectByBreedPolicy(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            IAdventurerBreedPolicy breedPolicy)
        {
            return TryRejectByBreedPolicy(ctx, null, candidate, breedPolicy);
        }

        internal static bool TryRejectByBreedPolicy(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            IAdventurerBreedPolicy breedPolicy)
        {
            string policyRejection;
            var policy = breedPolicy as AdventurerBreedPolicy;
            if (candidate == null
                || policy == null
                || !policy.TryRejectCandidate(ctx, actions, candidate, out policyRejection))
                return false;

            candidate.RejectionReason = policyRejection;
            return true;
        }

        private static IEnumerable<AdventurerCandidate> ApplyLegalEnemyTargetPreference(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> candidates)
        {
            var pool = (candidates ?? Enumerable.Empty<AdventurerCandidate>()).ToList();
            var hostile = pool.Where(candidate => IsUsefulHostileActorCandidate(ctx, candidate)).ToList();
            var preferred = new HashSet<AdventurerCandidate>(
                AdventurerActions.SelectPreferredLegalEnemyTargets(
                    hostile,
                    candidate => candidate.Target.IsSummoned(),
                    candidate => !candidate.IsRejected));

            return pool.Where(candidate =>
                !IsUsefulHostileActorCandidate(ctx, candidate)
                || preferred.Contains(candidate));
        }

        private static bool IsUsefulHostileActorCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null
                || candidate?.Target == null
                || !candidate.Target.IsAlive()
                || !candidate.Target.IsEnnemyWith(ctx.Fighter))
                return false;

            return candidate.IsDamage && candidate.EstimatedDamage > 0
                || candidate.IsDebuff
                || candidate.IsControl
                || candidate.IsMovement
                || candidate.Semantic != null && candidate.Semantic.TargetsEnemies;
        }

        private static bool IsPotentialRequiredMoveAttack(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && !candidate.IsSetup
                && candidate.EstimatedDamage > 0d
                && candidate.MovementCost > 0;
        }

        private static bool IsAtomicWholeTurnSetup(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsSetup
                && candidate.RequiresImmediateReplan
                && candidate.PlannedSetupSpellId > 0
                && candidate.PlannedFollowUpSpellId > 0
                && candidate.FollowUpScore > 0d;
        }

        internal static bool ShouldPromoteRequiredMoveAttack(
            AdventurerCandidate candidate,
            bool hasImmediateDamage)
        {
            return !hasImmediateDamage && IsPotentialRequiredMoveAttack(candidate);
        }

        private static double RequiredMoveAttackMinimumScore(AdventurerCandidate candidate)
        {
            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            var usefulDamage = targetLife > 0
                ? Math.Min(candidate.EstimatedDamage, targetLife)
                : candidate.EstimatedDamage;
            var lethal = targetLife > 0 && candidate.EstimatedDamage >= targetLife;
            var score = usefulDamage
                + (lethal ? 35d : 20d)
                - candidate.ApCost * 2d
                - candidate.MovementCost * 2d;
            return Math.Max(MinimumPositiveScore, score);
        }

        private static List<AdventurerCandidate> ApplyDominantElementDamagePreference(
            AdventurerContext ctx,
            List<AdventurerCandidate> scored)
        {
            if (ctx == null
                || scored == null
                || scored.Count == 0
                || ctx.DominantElement == AdventurerElement.Unknown
                || ctx.DominantElement == AdventurerElement.Neutral)
            {
                return scored ?? new List<AdventurerCandidate>();
            }

            var dominantSpells = new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var elementalOffense = scored
                .Where(IsElementalOffensiveCandidate)
                .ToList();
            var hasDominantDamage = elementalOffense.Any(candidate =>
                !DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx,
                    candidate,
                    dominantSpells));
            var hasAnyDamage = elementalOffense.Any(candidate =>
                candidate.EstimatedDamage > 0d);
            var emergencyOffElement = !hasDominantDamage
                && DominantElementOffensePolicy.ShouldAllowEmergencyOffElement(
                    DominantElementOffensePolicy.NearestEnemyDistance(ctx),
                    ctx.Fighter != null
                        && ctx.Fighter.Cell != null
                        && !AdventurerMovementPolicy.IsCellSafeFromEnemyAttackNextTurn(
                            ctx,
                            ctx.Fighter.Cell));
            // Dominant element is a preference, not a reason to spend the
            // entire turn walking when every dominant spell is unavailable
            // from the current board. Keep the last-resort hit explicit in
            // the trace; it is still rejected whenever a dominant hit exists.
            // Eniripsa's hybrid words also heal.  A non-lethal fire word on a
            // Water/Air/Earth profile must not become a damage fallback just
            // because the dominant attack is temporarily unavailable.
            var noDominantDamageFallback = ctx.Breed != PlayableBreedEnum.Eniripsa
                && !hasDominantDamage
                && hasAnyDamage;
            foreach (var candidate in elementalOffense.Where(candidate =>
                DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx,
                    candidate,
                    dominantSpells)))
            {
                if (emergencyOffElement || noDominantDamageFallback)
                {
                    candidate.AllowOffDominantElement = true;
                    candidate.Reason = string.IsNullOrWhiteSpace(candidate.Reason)
                        ? (emergencyOffElement
                            ? "off-element emergency fallback"
                            : "off-element last-resort damage")
                        : candidate.Reason + (emergencyOffElement
                            ? " off-element emergency fallback"
                            : " off-element last-resort damage");
                    candidate.UtilityPayoffReason = emergencyOffElement
                        ? "no dominant legal damage; melee/safety emergency"
                        : "no dominant legal damage on the current board";
                    continue;
                }

                if (DominantElementOffensePolicy.AllowsException(ctx, candidate))
                    continue;

                candidate.RejectionReason = "off-element offense";
            }

            return scored
                .Where(candidate => candidate != null && !candidate.IsRejected)
                .ToList();
        }

        private static bool IsElementalOffensiveCandidate(AdventurerCandidate candidate)
        {
            // A buff can contain a damage modifier (Zobal masks, Iop boosts,
            // portal setup, ...), but it is not an elemental attack.  Treating
            // that modifier as damage makes the dominant-element filter reject
            // the very setup that unlocks the next hit.
            if (candidate == null || candidate.Semantic == null)
            {
                return false;
            }

            var hasDamage = candidate.IsDamage
                || candidate.Semantic.Damages.Any(effect => effect != null && effect.AverageValue > 0);

            // A spell can steal a stat and deal elemental damage at the same
            // time.  Keep it in the element filter: the support part must not
            // let an off-element hit bypass the dominant-element rule.  Pure
            // buffs, heals, summons and setup spells have no damage payload
            // and therefore naturally return false here.
            return hasDamage;
        }

        private static IEnumerable<AdventurerCandidate> ApplyEngagementDamageFilter(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> candidates)
        {
            var pool = (candidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToList();

            if (!NeedsEnemyEngagement(ctx))
                return pool;

            var damageOnly = pool
                .Where(candidate => !candidate.IsRejected
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0)
                .ToList();

            if (damageOnly.Count == 0)
                return pool;

            var breedOpeners = pool
                .Where(candidate => !candidate.IsRejected && IsBreedPressureSetup(ctx, candidate))
                .ToList();

            return breedOpeners.Count > 0 ? breedOpeners.Concat(damageOnly) : damageOnly;
        }

        internal static bool IsBreedPressureSetup(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return false;

            if (candidate.MechanicPayoffEvaluated && candidate.MechanicPayoffScore > 0d)
                return true;

            // A critical shield is an immediate defensive action. Keep it in
            // the pool even when a direct attack is also available; its final
            // emergency priority is assigned during scoring.
            if (IsProtection(candidate.Semantic) && LifeRatio(candidate) <= 0.35d)
                return true;

            if (ctx.Breed == PlayableBreedEnum.Sacrieur
                && (candidate.SpellId == 12737 || candidate.SpellId == 12743))
                return true;

            if (ctx.Breed == PlayableBreedEnum.Zobal
                && (candidate.SpellId == 13386
                    || candidate.SpellId == 13387
                    || candidate.SpellId == 13388))
                return true;

            if (ctx.Breed == PlayableBreedEnum.Eniripsa
                && candidate.IsSummon
                && candidate.SpellId == 25795)
                return true;

            if (ctx.Breed == PlayableBreedEnum.Eniripsa
                && candidate.SpellId == 25742
                && candidate.Target != null)
                return true;

            // Cra Représailles weakens the team focus target: the payoff is
            // the group's next hits, not the caster's own estimate.
            if (ctx.Breed == PlayableBreedEnum.Cra
                && candidate.SpellId == 13088
                && candidate.Target != null)
                return true;

            if ((ctx.Breed == PlayableBreedEnum.Iop && candidate.SpellId == 13112
                    || ctx.Breed == PlayableBreedEnum.Pandawa && candidate.SpellId == 12816)
                && candidate.Target != null)
                return true;

            if (ctx.Breed == PlayableBreedEnum.Sadida
                && candidate.IsSummon
                && candidate.SpellId == 13564)
                return true;

            if (ctx.Breed == PlayableBreedEnum.Enutrof
                && candidate.IsSummon
                && (candidate.SpellId == 13328 || candidate.SpellId == 13354))
                return true;

            // Feca Rempart is a pressure opener: it must survive the
            // engagement damage filter and the utility-vs-damage gate so the
            // Feca can shield its group on cooldown when enemies are close.
            if (ctx.Breed == PlayableBreedEnum.Feca && candidate.SpellId == 6)
                return true;

            // Xelor Contre is the breed's only self-defense: once the policy
            // proved a threat or missing-health payoff, it must survive the
            // utility-vs-damage gate like the other breed pressure openers.
            if (ctx.Breed == PlayableBreedEnum.Xelor && candidate.SpellId == 94)
                return true;

            return ctx.Breed == PlayableBreedEnum.Osamodas && candidate.IsSummon;
        }

        private IEnumerable<AdventurerCandidate> GenerateCandidates(
            AdventurerContext ctx,
            AdventurerActions actions,
            IAdventurerBreedPolicy breedPolicy,
            Func<bool> planningExpired = null)
        {
            if (ctx == null || actions == null)
                yield break;

            var streams = actions.GetKnownSpellFacts()
                .Where(entry => entry?.Semantic != null)
                .OrderByDescending(entry => CandidateGenerationPriority(entry.SpellId, entry.Semantic))
                .ThenBy(entry => entry.SpellId)
                .Select(entry => LimitCandidatesForSpell(
                        GenerateCandidatesForSpell(ctx, actions, breedPolicy, entry, planningExpired),
                        planningExpired)
                    .GetEnumerator())
                .ToList();
            streams.Add(LimitCandidatesForSpell(
                    m_alliedPortalCandidates.Generate(ctx, actions, planningExpired),
                    planningExpired)
                .GetEnumerator());
            var generatedCount = 0;
            var generationClock = Stopwatch.StartNew();
            try
            {
                var producedCandidate = true;
                while (producedCandidate)
                {
                    producedCandidate = false;
                    foreach (var stream in streams)
                    {
                        if (planningExpired != null && planningExpired()
                            || ShouldStopCandidateGeneration(
                            generationClock.ElapsedMilliseconds,
                            generatedCount,
                            0))
                            yield break;
                        if (!stream.MoveNext())
                            continue;

                        if (planningExpired != null && planningExpired())
                            yield break;

                        producedCandidate = true;
                        generatedCount++;
                        yield return stream.Current;
                    }
                }
            }
            finally
            {
                foreach (var stream in streams)
                    stream.Dispose();
            }
        }

        private IEnumerable<AdventurerCandidate> GenerateCandidatesForSpell(
            AdventurerContext ctx,
            AdventurerActions actions,
            IAdventurerBreedPolicy breedPolicy,
            AdventurerSpellFacts facts,
            Func<bool> planningExpired = null)
        {
            if (AdventurerActions.IsSelfCenteredDamageSpell(facts.Semantic))
            {
                foreach (var cell in SelectSelfCenteredDamageCells(ctx, actions, facts.SpellId))
                {
                    if (planningExpired != null && planningExpired())
                        yield break;

                    var candidate = CreateSelfCenteredDamageCandidate(ctx, facts, cell);
                    RejectInvalid(ctx, actions, candidate, breedPolicy);
                    yield return candidate;
                }

                yield break;
            }

            var summonRiderActorCast = ctx != null
                && ctx.Breed == PlayableBreedEnum.Eniripsa
                && EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(facts.SpellId);
            var actorTargetedRider = ctx != null
                && ctx.Breed == PlayableBreedEnum.Eniripsa
                && EniripsaAdventurerPolicy.IsActorTargetedRiderSpell(facts.SpellId);
            var actorTargetedSadidaTreeTransform = ctx != null
                && ctx.Breed == PlayableBreedEnum.Sadida
                && SadidaAdventurerPolicy.IsTreeTransformationSpell(facts.SpellId);
            var casterOnlyZeroRangeRider = ShouldKeepZeroRangeSelfSpellActorTargeted(
                facts.Semantic,
                facts.Spell?.CurrentSpellLevel != null
                    ? (int)facts.Spell.CurrentSpellLevel.MinRange
                    : -1,
                facts.Spell?.CurrentSpellLevel != null
                    ? (int)facts.Spell.CurrentSpellLevel.Range
                    : -1);
            if (!summonRiderActorCast
                && !actorTargetedRider
                && !actorTargetedSadidaTreeTransform
                && !casterOnlyZeroRangeRider
                && (IsCellTargetedSpell(facts.Semantic)
                    || breedPolicy != null && breedPolicy.UsesCellTargeting(facts.SpellId, facts.Semantic)))
            {
                foreach (var cell in SelectFreeCellsForCellSpell(ctx, breedPolicy, facts.SpellId, facts.Semantic))
                {
                    if (planningExpired != null && planningExpired())
                        yield break;

                    var candidate = CreateCellCandidate(ctx, facts, cell);
                    RejectInvalid(ctx, actions, candidate, breedPolicy);
                    yield return candidate;
                }

                yield break;
            }

            {
            foreach (var target in SelectDamageTargets(ctx, breedPolicy, facts))
                foreach (var castCell in SelectDamageCastCells(ctx, facts.Semantic, target))
                {
                    if (planningExpired != null && planningExpired())
                        yield break;

                    var candidate = CreateCandidate(ctx, facts, target);
                    candidate.CastCell = castCell;
                    ApplyPlannedPosition(ctx, actions, candidate);
                    RejectInvalid(ctx, actions, candidate, breedPolicy);
                    yield return candidate;
                }
            }
        }

        internal static bool ShouldStopCandidateGeneration(int generatedCount, int generatedForSpell)
        {
            return generatedCount >= MaximumGeneratedCandidates
                || generatedForSpell >= MaximumCandidatesPerSpell;
        }

        internal static bool ShouldStopCandidateGeneration(
            long elapsedMilliseconds,
            int generatedCount,
            int generatedForSpell)
        {
            return elapsedMilliseconds >= CandidateGenerationBudgetMs
                || ShouldStopCandidateGeneration(generatedCount, generatedForSpell);
        }

        internal static IEnumerable<AdventurerCandidate> LimitCandidatesForSpell(
            IEnumerable<AdventurerCandidate> candidates,
            Func<bool> planningExpired = null)
        {
            if (candidates == null)
                yield break;

            AdventurerCandidate firstRejected = null;
            var scanned = 0;
            var accepted = 0;
            foreach (var candidate in candidates)
            {
                if (planningExpired != null && planningExpired())
                    yield break;

                if (scanned++ >= MaximumScannedCandidatesPerSpell)
                    break;
                if (candidate == null)
                    continue;
                if (candidate.IsRejected)
                {
                    firstRejected = firstRejected ?? candidate;
                    continue;
                }

                yield return candidate;
                accepted++;
                if (accepted >= MaximumCandidatesPerSpell)
                    yield break;
            }

            if (accepted == 0 && firstRejected != null)
                yield return firstRejected;
        }

        internal static int CandidateGenerationPriority(int spellId, SpellSemantic semantic)
        {
            if (semantic == null)
                return 0;

            // Bomb placement is the Roublard setup. Generate it before direct
            // damage so the 100 ms budget cannot hide the wall.
            if (spellId == 13444 || spellId == 13435 || spellId == 13436 || spellId == 13491)
                return 660000;

            // Detonateur is evaluated against the live bomb network. Generate
            // it before direct damage so a proven lethal explosion is not
            // hidden by the planner time budget.
            if (spellId == 13432)
                return 650000;

            // A ready Roublard wall is useless if Botte/Aimantation are only
            // generated after every direct hit. The 100 ms candidate budget
            // can expire before reaching them, so expose the wall-control
            // choices immediately after Detonateur. Their advisor still
            // rejects casts that do not produce a real wall payoff.
            if (spellId == 13434 || spellId == 13437)
                return 640000;

            // Roublabot uses a custom summon handler, so its semantic does not
            // advertise IsSummon. Entourloupe is likewise a wall repair before
            // it is a generic movement spell. Keep both inside the same early
            // Roublard utility window.
            if (spellId == 13429)
                return 630000;
            if (spellId == 13439)
                return 620000;

            // The Osamodas charge is the invocation setup. It must be
            // generated before the summon and damage streams so the 100 ms
            // candidate budget cannot hide it and the plan can order
            // charge -> invocation.
            if (spellId == 14025 || spellId == 14026 || spellId == 14028)
                return 670000;

            // A live Mutilation/Berserk recast is a survival decision gated
            // by the Sacrieur shield window. Generate it before the direct
            // damage streams so the candidate budget cannot hide the recast
            // while the fighter life sits in that window.
            if (spellId == 12737 || spellId == 12743)
                return 665000;

            if (AdventurerActions.IsDirectOffensiveSpell(spellId, semantic))
                return 500000 + Math.Min(100000, semantic.TotalAverageDamage * 100 / Math.Max(1, semantic.ApCost));
            if (semantic.IsHeal)
                return 400000;
            if (semantic.IsSummon)
                return 350000;
            if (semantic.IsControl || semantic.IsDebuff)
                return 300000;
            if (semantic.IsBuff)
                return 250000;
            if (IsSetup(semantic))
                return 200000;

            return 100000;
        }

        private static IEnumerable<Cell> SelectDamageCastCells(
            AdventurerContext ctx,
            SpellSemantic semantic,
            FightActor target)
        {
            if (target?.Cell == null)
                yield break;

            if (!UsesAreaCastCellSearch(semantic) || ctx?.Fighter?.Fight?.Map == null)
            {
                yield return target.Cell;
                yield break;
            }

            var targetPoint = target.Position.Point;
            var radius = Math.Max(1, Math.Min(semantic.ZoneSize, 4));
            foreach (var cell in ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && targetPoint.ManhattanDistanceTo(new MapPoint(cell)) <= radius)
                .OrderBy(cell => cell.Id == target.Cell.Id ? 0 : 1)
                .ThenBy(cell => targetPoint.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id))
            {
                yield return cell;
            }
        }

        internal static bool UsesAreaCastCellSearch(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.ZoneSize > 0
                && (semantic.HasNonPointZone || semantic.ZoneShape != SpellShapeEnum.P);
        }

        private static IEnumerable<FightActor> SelectDamageTargets(
            AdventurerContext ctx,
            IAdventurerBreedPolicy breedPolicy,
            AdventurerSpellFacts facts)
        {
            var selected = SelectTargets(ctx, breedPolicy, facts.SpellId, facts.Semantic);
            if (!UsesAreaCastCellSearch(facts.Semantic)
                || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
            {
                return selected;
            }

            return selected
                .Concat(AdventurerActions.GetPreferredEnemyTargets(ctx))
                .GroupBy(target => target.Id)
                .Select(group => group.First());
        }

        private static void ApplyPlannedPosition(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (ctx?.Breed != PlayableBreedEnum.Feca
                || candidate == null
                || candidate.SpellId != 6
                || candidate.Target != ctx.Fighter)
            {
                return;
            }

            var protectionPlan = actions.FindSelfCenteredProtectionPlan(candidate.SpellId);
            if (protectionPlan == null)
                return;

            candidate.MoveCell = protectionPlan.MoveCell;
            candidate.MovementCost = protectionPlan.MovementCost;
            candidate.CastCell = protectionPlan.CastCell;
            candidate.Reason = "Feca rempart position";
        }

        private static IEnumerable<Cell> SelectSelfCenteredDamageCells(AdventurerContext ctx, AdventurerActions actions, int spellId)
        {
            if (ctx?.Fighter == null || ctx.Fighter.Fight == null || actions == null)
                yield break;

            var origin = ctx.Fighter.Position.Point;
            if (ctx.Fighter.Cell != null
                && actions.CanCastOnCellFromCell(spellId, ctx.Fighter.Cell, ctx.Fighter.Cell)
                && actions.WouldHitEnemy(spellId, ctx.Fighter.Cell))
                yield return ctx.Fighter.Cell;

            if (!ctx.Fighter.CanMove() || ctx.Fighter.MP <= 0)
                yield break;

            foreach (var cell in ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && IsFreeUnmarkedCell(ctx, cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= ctx.Fighter.MP)
                .OrderBy(cell => DistanceToNearestEnemyOrMax(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id))
            {
                if (actions.CanCastOnCellFromCell(spellId, cell, cell)
                    && actions.WouldHitEnemy(spellId, cell))
                    yield return cell;
            }
        }

        private static IEnumerable<Cell> SelectFreeCellsForCellSpell(
            AdventurerContext ctx,
            IAdventurerBreedPolicy breedPolicy,
            int spellId,
            SpellSemantic semantic)
        {
            if (ctx == null || semantic == null)
                yield break;

            if (ctx.Fighter == null)
            {
                yield return Cell.Null;
                yield break;
            }

            if (ctx.Fighter.Fight == null || ctx.Fighter.Fight.Map == null)
                yield break;

            var policyCells = breedPolicy != null ? breedPolicy.SelectCellTargets(ctx, spellId, semantic) : null;
            if (policyCells != null)
            {
                foreach (var cell in policyCells)
                    yield return cell;
                yield break;
            }

            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic.Range > 0 ? semantic.Range : 3, 8));
            var reachableRange = semantic.IsSummon
                ? maxRange
                : Math.Max(maxRange, maxRange + Math.Max(0, ctx.Fighter.MP));
            var cells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null && cell.Walkable && !cell.NonWalkableDuringFight && IsFreeUnmarkedCell(ctx, cell))
                .Where(cell => origin.ManhattanDistanceTo(new MapPoint(cell)) <= reachableRange);

            if (semantic.IsSummon)
            {
                foreach (var cell in cells
                    .OrderBy(cell => DistanceToNearestEnemyOrMax(ctx, cell))
                    .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                    .ThenBy(cell => cell.Id)
                    .Take(12))
                {
                    yield return cell;
                }

                yield break;
            }

            foreach (var cell in cells
                .OrderBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => DistanceToNearestEnemyOrMax(ctx, cell))
                .ThenBy(cell => cell.Id)
                .Take(16))
            {
                yield return cell;
            }
        }

        private static IEnumerable<FightActor> SelectTargets(
            AdventurerContext ctx,
            IAdventurerBreedPolicy breedPolicy,
            int spellId,
            SpellSemantic semantic)
        {
            if (semantic == null)
                yield break;

            if (ctx?.Breed == PlayableBreedEnum.Zobal
                && ctx.Fighter != null
                && (spellId == 13386 || spellId == 13387 || spellId == 13388))
            {
                yield return ctx.Fighter;
                yield break;
            }

            var policyTargets = breedPolicy != null ? breedPolicy.SelectActorTargets(ctx, spellId, semantic) : null;
            if (policyTargets != null)
            {
                foreach (var target in AdventurerActions.FilterSummonedEnemyTargets(ctx, policyTargets))
                    yield return target;
                yield break;
            }

            var directDamage = AdventurerActions.IsDirectOffensiveSpell(spellId, semantic);
            if (semantic.IsOffensive
                || directDamage
                || semantic.IsDebuff
                || semantic.IsControl
                || IsHostileMovement(semantic)
                || IsEnemyTargetedUtilityBuff(semantic))
            {
                foreach (var enemy in (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderBy(enemy => enemy.IsSummoned() ? 1 : 0)
                    .ThenByDescending(enemy => ScoreTargetForHostileSpell(ctx, enemy, semantic))
                    .ThenBy(enemy => enemy.Id))
                {
                    yield return enemy;
                }

                yield break;
            }

            if (semantic.IsHeal || IsProtection(semantic) || (semantic.IsBuff && !semantic.TargetsEnemies))
            {
                foreach (var ally in (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive())
                    .OrderByDescending(ally => ScoreTargetForSupportSpell(ctx, ally, semantic))
                    .ThenBy(ally => ally.Id))
                {
                    yield return ally;
                }

                yield break;
            }

            if (semantic.TargetsSelf && ctx.Fighter != null)
                yield return ctx.Fighter;
        }

        private static bool IsFreeUnmarkedCell(AdventurerContext ctx, Cell cell)
        {
            return ctx?.Fighter?.Fight != null
                && cell != null
                && ctx.Fighter.Fight.IsCellFree(cell)
                && !ctx.Fighter.Fight.GetTriggers()
                    .Any(trigger => trigger.CenterCell != null && trigger.CenterCell.Id == cell.Id);
        }

        private static double ScoreTargetForHostileSpell(AdventurerContext ctx, FightActor target, SpellSemantic semantic)
        {
            if (target == null || semantic == null)
                return 0d;

            var damage = AdventurerDamageEstimator.Estimate(semantic, ctx?.Fighter, target);
            var usefulDamage = damage > 0
                ? Math.Min(damage, target.LifePoints > 0 ? target.LifePoints : damage)
                : 0d;
            var score = usefulDamage;

            if (damage > 0 && target.LifePoints > 0 && damage >= target.LifePoints)
                score += 65d;

            if (semantic.IsControl)
                score += Math.Min(25d, 6d + target.AP + target.MP);
            if (semantic.IsDebuff)
                score += Math.Min(18d, 4d + target.AP + target.MP);

            // Target value: what this enemy would do to us (threat) and how
            // close it is to dying (squishiness). A dangerous enemy that a
            // single turn can finish outranks a harmless tanky one — this is
            // the "real player" focus rule, and it reuses the projected
            // damage the movement policy already computes.
            if (ctx?.Fighter != null)
            {
                var threat = EnemyIntentEstimator.EstimateThreat(ctx, target);
                score += Math.Min(55d, threat.TotalDamage * 0.06d);

                if (target.MaxLifePoints > 0)
                {
                    var lifeRatio = target.LifePoints / (double)target.MaxLifePoints;
                    if (lifeRatio <= 0.25d)
                        score += 34d;
                    else
                        score += (1d - lifeRatio) * 12d;
                }
            }

            var distance = DistanceFromFighter(ctx, target.Cell);
            if (distance >= 0)
                score -= distance * 0.35d;

            // Commitment: the target the adventurer focused last turn keeps a
            // small edge so the focus does not zigzag between enemies.
            var memory = ctx?.Brain?.GetOrCreateFightState(
                AdventurerTurnMemory.FightStateKey,
                () => new AdventurerTurnMemory());
            if (memory?.PreviousTargetId != null && memory.PreviousTargetId.Value == target.Id)
                score += 12d;

            // Team focus consensus: when an ally already dealt damage to this
            // enemy this round, joining the same target concentrates the
            // team's fire — the fastest way to remove a threat before it can
            // heal, buff or flee. Scaled by how much the ally already
            // invested so the consensus follows the strongest engagement.
            if (ctx?.TeamSnapshot != null)
            {
                var alliedFocus = ctx.TeamSnapshot.Intents
                    .Where(intent => intent != null
                        && intent.Kind == Teamwork.AdventurerTeamIntentKind.FocusDamage
                        && intent.TargetId == target.Id
                        && intent.ProducerId != (ctx.Fighter != null ? ctx.Fighter.Id : 0d))
                    .ToList();
                if (alliedFocus.Count > 0)
                {
                    var invested = alliedFocus.Sum(intent => Math.Max(0d, intent.ExpectedValue));
                    score += Math.Min(45d, 18d + alliedFocus.Count * 6d) + Math.Min(20d, invested * 0.01d);
                }
            }

            return score;
        }

        private static double ScoreTargetForSupportSpell(AdventurerContext ctx, FightActor target, SpellSemantic semantic)
        {
            if (target == null || semantic == null)
                return 0d;

            var missingHp = MissingHp(target);
            var lowLifeBonus = Math.Max(0d, 1d - LifeRatio(target)) * 30d;
            var score = Math.Min(semantic.TotalAverageHeal, missingHp > 0 ? missingHp : semantic.TotalAverageHeal) * 1.2d
                + lowLifeBonus;

            if (IsProtection(semantic))
                score += lowLifeBonus > 15d ? 30d : 12d;
            if (semantic.IsBuff && !semantic.TargetsEnemies)
                score += target == ctx?.Fighter ? 8d : 16d;

            var distance = DistanceFromFighter(ctx, target.Cell);
            if (distance >= 0)
                score -= distance * 0.2d;

            return score;
        }

        private static AdventurerCandidate CreateCandidate(
            AdventurerContext ctx,
            AdventurerSpellFacts facts,
            FightActor target)
        {
            var semantic = facts.Semantic;
            var directDamage = AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, semantic);
            var summonRiderActorCast = ctx.Breed == PlayableBreedEnum.Eniripsa
                && EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(facts.SpellId);
            var enemyUtilityBuff = !summonRiderActorCast && IsEnemyTargetedUtilityBuff(semantic);
            return new AdventurerCandidate
            {
                Spell = facts.Spell,
                SpellId = facts.SpellId,
                Semantic = semantic,
                Target = target,
                TargetId = target != null ? target.Id : 0,
                TargetsCaster = target != null && target == ctx?.Fighter,
                CastCell = target != null ? target.Cell : null,
                ApCost = semantic.ApCost,
                IsDamage = directDamage && TargetsEnemy(ctx, target),
                IsHeal = semantic.TotalAverageHeal > 0
                    && (target == null || TargetsAlly(ctx, target)),
                IsBuff = semantic.IsBuff,
                IsDebuff = semantic.IsDebuff,
                IsControl = semantic.IsControl || enemyUtilityBuff,
                IsSummon = (semantic.IsSummon
                        && !(ctx.Breed == PlayableBreedEnum.Eniripsa
                            && (EniripsaAdventurerPolicy.SummonsOnlyOnFreeCell(facts.SpellId)
                                || EniripsaAdventurerPolicy.IsActorTargetedRiderSpell(facts.SpellId))))
                    || facts.SpellId == 13429
                    || ctx.Breed == PlayableBreedEnum.Osamodas
                        && OsamodasAdventurerPolicy.IsOsamodasSummonSpell(facts.SpellId),
                IsMovement = semantic.IsMovement,
                IsSetup = !enemyUtilityBuff && (IsSetup(semantic) || IsSpecialSetup(semantic, directDamage)),
                EstimatedDamage = AdventurerDamageEstimator.Estimate(semantic, ctx?.Fighter, target),
                EstimatedHeal = semantic.TotalAverageHeal,
                TargetLifePoints = target != null ? target.LifePoints : 0,
                TargetMaxLifePoints = target != null ? target.MaxLifePoints : 0,
                TargetAP = target != null ? target.AP : 0,
                TargetMP = target != null ? target.MP : 0
            };
        }

        private static AdventurerCandidate CreateCellCandidate(
            AdventurerContext ctx,
            AdventurerSpellFacts facts,
            Cell cell)
        {
            var semantic = facts.Semantic;
            var directDamage = AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, semantic);
            return new AdventurerCandidate
            {
                Spell = facts.Spell,
                SpellId = facts.SpellId,
                Semantic = semantic,
                CastCell = cell,
                ApCost = semantic.ApCost,
                IsDamage = directDamage,
                IsHeal = semantic.TotalAverageHeal > 0,
                IsBuff = semantic.IsBuff,
                IsDebuff = semantic.IsDebuff,
                IsControl = semantic.IsControl,
                IsSummon = semantic.IsSummon || facts.SpellId == 13429
                    || semantic.HasCapability(SpellCapability.SummonsCreature)
                    || ctx.Breed == PlayableBreedEnum.Osamodas
                        && OsamodasAdventurerPolicy.IsOsamodasSummonSpell(facts.SpellId),
                IsMovement = semantic.IsMovement,
                IsSetup = IsSetup(semantic) || IsSpecialSetup(semantic, directDamage),
                EstimatedDamage = AdventurerDamageEstimator.Estimate(semantic, ctx?.Fighter, null),
                EstimatedHeal = semantic.TotalAverageHeal
            };
        }

        private static AdventurerCandidate CreateSelfCenteredDamageCandidate(AdventurerContext ctx, AdventurerSpellFacts facts, Cell cell)
        {
            var semantic = facts.Semantic;
            return new AdventurerCandidate
            {
                Spell = facts.Spell,
                SpellId = facts.SpellId,
                Semantic = semantic,
                CastCell = cell,
                ApCost = semantic.ApCost,
                IsDamage = true,
                IsBuff = semantic.IsBuff,
                EstimatedDamage = AdventurerDamageEstimator.Estimate(semantic, ctx?.Fighter, null)
            };
        }

        private void RejectInvalid(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            IAdventurerBreedPolicy breedPolicy)
        {
            if (candidate.CastCell == null || (candidate.Target == null
                && !IsCellTargetedCandidate(candidate)
                && (breedPolicy == null || !breedPolicy.UsesCellTargeting(candidate.SpellId, candidate.Semantic))))
            {
                candidate.RejectionReason = "missing target";
                return;
            }

            if (candidate.IsSummon && !CanAddSummon(ctx))
            {
                candidate.RejectionReason = "summon limit reached";
                return;
            }

            if (ctx.Breed == PlayableBreedEnum.Zobal
                && (candidate.SpellId == 13386
                    || candidate.SpellId == 13387
                    || candidate.SpellId == 13388))
            {
                candidate.IsSetup = true;
                candidate.IsBuff = true;
            }

            if (TryRejectByBreedPolicy(ctx, actions, candidate, breedPolicy))
                return;

            if (IsOsamodasOwnedSummonUtility(ctx, candidate))
            {
                candidate.IsDamage = false;
                candidate.EstimatedDamage = 0;
                candidate.IsBuff = true;
                candidate.IsSetup = false;
            }

            // Generic Iop-contract gate: a self-cast damage boost is only kept
            // when a boosted follow-up this same turn beats the best simple
            // hit. Breeds that own a proven boost evaluator (Iop, Ecaflip,
            // Pandawa, ...) veto or prove their boosts themselves and stay
            // outside this shared gate.
            if (candidate.IsBuff
                && candidate.TargetsCaster
                && !candidate.IsDamage
                && HasDamageBuffPayload(candidate)
                && !BreedHasProvenBoostModule(ctx.Breed)
                && !BoostBeatsSimpleHit(ctx, actions, candidate))
            {
                candidate.RejectionReason = "self boost has no proven burst advantage";
                return;
            }

            var isEniripsaLapino = ctx.Breed == PlayableBreedEnum.Eniripsa
                && candidate.IsSummon
                && candidate.SpellId == 25795;
            var isOsamodasPrioritySummon = ctx.Breed == PlayableBreedEnum.Osamodas
                && candidate.IsSummon;
            var mustCastFromCurrentCell = ctx.Fighter != null
                && ctx.Fighter.AP > candidate.ApCost
                && ((candidate.IsSummon && !isEniripsaLapino && !isOsamodasPrioritySummon)
                    || IsNonOffensiveSupportMove(candidate));

            if (mustCastFromCurrentCell)
            {
                var canCastNow = candidate.Target != null
                    ? actions.CanCastFromCurrentCell(candidate.SpellId, candidate.Target)
                    : actions.CanCastOnCellFromCurrentCell(candidate.SpellId, candidate.CastCell);

                if (!canCastNow)
                {
                    candidate.RejectionReason = "no legal current-cell cast";
                    return;
                }

                candidate.MoveCell = null;
                candidate.MovementCost = 0;
            }
            else
            {
                // Area spells are generated with a concrete centre chosen
                // around the selected enemy. Keep that centre when building
                // the movement plan; recomputing from the actor target throws
                // away valid casts such as Sram Fourberie beside its target.
                var plan = candidate.Target != null
                    ? ShouldUseExplicitAreaCastCell(candidate)
                        ? actions.FindCastPlanOnCell(candidate.SpellId, candidate.CastCell)
                        : actions.FindCastPlan(candidate.SpellId, candidate.Target)
                    : actions.FindCastPlanOnCell(candidate.SpellId, candidate.CastCell);

                if (plan == null)
                {
                    candidate.RejectionReason = "no legal cast plan";
                    return;
                }

                if (!AdventurerActions.CanKeepActorTargetAfterMove(
                    ctx.Fighter?.Id ?? 0,
                    candidate.Target?.Id ?? 0,
                    plan.MoveCell != null))
                {
                    candidate.RejectionReason = "self target moves with caster";
                    return;
                }

                candidate.CastCell = plan.CastCell;
                candidate.MoveCell = plan.MoveCell;
                candidate.MovementCost = plan.MovementCost;
            }

            if (candidate.CastCell != null
                && actions != null
                && ShouldRejectTargetlessDamageWithoutEnemy(
                    candidate.Target != null,
                    candidate.IsDamage,
                    actions.GetDamageZoneEnemies(
                        candidate.SpellId,
                        candidate.CastCell,
                        candidate.MoveCell).Count))
            {
                candidate.RejectionReason = "damage zone misses enemy";
                return;
            }

            if (candidate.MoveCell != null
                && ctx.TurnCoordinator != null
                && !ctx.TurnCoordinator.CanPlanMovement)
            {
                candidate.RejectionReason = "action required before another movement";
                return;
            }

            if (candidate.SpellId > 0
                && candidate.CastCell != null
                && !actions.CanCastByHistory(candidate.SpellId, candidate.CastCell))
            {
                candidate.RejectionReason = "spell history/cooldown blocks cast";
                return;
            }

            if (breedPolicy != null && breedPolicy.AllowsContactTrade(ctx, candidate))
                candidate.AllowUnsafeActionMove = true;

            string executionRejection;
            if (!actions.CanExecutePlannedCandidate(candidate, out executionRejection))
            {
                candidate.RejectionReason = executionRejection;
                return;
            }

            var contractTarget = candidate.Target;
            if (contractTarget == null && candidate.IsDamage)
            {
                contractTarget = actions.GetDamageZoneEnemies(candidate.SpellId, candidate.CastCell, candidate.MoveCell)
                    .FirstOrDefault();
            }

            // A cell-targeted offensive area keeps its real free centre in
            // candidate.CastCell, while the raw target-mask contract still
            // needs an affected enemy cell to prove the damage outcome.
            var contractEvaluationCell = candidate.Target == null
                && candidate.IsDamage
                && contractTarget?.Cell != null
                ? contractTarget.Cell
                : candidate.CastCell;

            AdventurerContractOutcomeEvaluator.Instance.Evaluate(
                candidate,
                ctx.Breed,
                ctx.Fighter,
                contractTarget,
                contractEvaluationCell);
            if (candidate.Target == null
                && candidate.IsDamage
                && breedPolicy != null
                && breedPolicy.UsesCellTargeting(candidate.SpellId, candidate.Semantic)
                && candidate.ContractOutcome != null
                && !candidate.ContractOutcome.HasMeaningfulOutcome
                && actions.GetDamageZoneEnemies(candidate.SpellId, candidate.CastCell, candidate.MoveCell).Count > 0
                && string.Equals(
                    candidate.ContractOutcome.Reason,
                    "contract.no_meaningful_outcome",
                    StringComparison.Ordinal))
            {
                // The raw target-mask evaluator is target-centric and cannot
                // prove an offensive area whose real target is a free cell.
                // The runtime zone has already proved an enemy hit here.
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "cell-targeted damage area hits enemy");
            }
            if (candidate.ContractOutcome != null && !candidate.ContractOutcome.HasMeaningfulOutcome)
            {
                candidate.RejectionReason = "spell contract: " + candidate.ContractOutcome.Reason;
                return;
            }

            if (candidate.MoveCell != null
                && ctx.Fighter != null
                && ctx.Fighter.AP > candidate.ApCost
                && IsNonOffensiveSupportMove(candidate)
                && !IsOsamodasOwnedSummonUtility(ctx, candidate))
            {
                candidate.RejectionReason = "support move-before-cast would leave AP";
                return;
            }

            if (candidate.MoveCell != null
                && ctx.Fighter != null
                && ctx.Fighter.AP > candidate.ApCost
                && candidate.IsSetup
                && !candidate.IsDamage)
            {
                candidate.RejectionReason = "setup move-before-cast would leave AP";
                return;
            }

            if (candidate.MoveCell != null
                && ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && (actions.HasTackleRiskWithRemainingAp()
                    || actions.MovePathRisksTackle(candidate.MoveCell)))
            {
                candidate.RejectionReason = actions.HasTackleRiskWithRemainingAp()
                    ? "move rejected while locked with AP remaining"
                    : "move-before-cast path risks tackle";
                return;
            }

            if (candidate.IsDamage
                && (candidate.Target == null || TargetsEnemy(ctx, candidate.Target))
                && candidate.Target != null
                && !actions.WouldDamageHitTarget(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell,
                    candidate.MoveCell))
            {
                candidate.RejectionReason = "damage zone misses target";
                return;
            }

            if (candidate.IsDamage
                && (candidate.Target == null || TargetsEnemy(ctx, candidate.Target))
                && !candidate.IsPortalRouted
                && actions.WouldHitAlly(candidate.SpellId, candidate.CastCell, candidate.MoveCell))
            {
                candidate.RejectionReason = "friendly fire risk";
                return;
            }

            if (candidate.IsDamage)
            {
                candidate.AreaDamageEnemyCount = actions.CountDamageZoneEnemies(
                    candidate.SpellId,
                    candidate.CastCell,
                    candidate.MoveCell);
                var affectedTargets = actions.GetDamageZoneEnemies(
                    candidate.SpellId,
                    candidate.CastCell,
                    candidate.MoveCell);
                candidate.AffectedTargets = affectedTargets
                    .Select(target => new AdventurerSimulatedTarget(
                        target.Id,
                        target.LifePoints,
                        target.MaxLifePoints,
                        AdventurerDamageEstimator.Estimate(
                            candidate.Semantic,
                            ctx?.Fighter,
                            target),
                        target.AP,
                        target.MP))
                    .ToArray();
            }

            if (ctx.Breed == PlayableBreedEnum.Eliotrope
                && candidate.IsDamage
                && !candidate.IsPortalRouted
                && !IsDirectLethal(candidate)
                && !AllowsEliotropeDirectFallback(ctx))
            {
                candidate.RejectionReason = "eliotrope direct non-lethal rejected";
                return;
            }

            if (IsHostileMovement(candidate.Semantic)
                && !TargetsEnemy(ctx, candidate.Target)
                && (breedPolicy == null || !breedPolicy.AllowsHostileMovementTarget(ctx, candidate)))
            {
                candidate.RejectionReason = "hostile movement needs enemy target";
                return;
            }

            AdventurerTacticalZoneEvaluator.Evaluate(ctx, candidate);

            var mechanicCandidateAdvisor = AdventurerMechanicRegistry.Instance.Resolve(ctx.Breed)
                as IBreedMechanicCandidateAdvisor;
            if (mechanicCandidateAdvisor != null)
            {
                // A class module may already have proved a payoff while it
                // collected the intention (for example the Zobal mask that
                // unlocks the next hit).  The generic advisor adds facts; it
                // must not erase that proof before the common scorer ranks it.
                var declaredPayoffScore = candidate.MechanicPayoffScore;
                var declaredPayoffReason = candidate.MechanicPayoffReason;
                var declaredPriority = candidate.MechanicPriority;
                var declaredPayoffEvaluated = candidate.MechanicPayoffEvaluated;
                var mechanicEvaluation = mechanicCandidateAdvisor.EvaluateCandidate(ctx, candidate);
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = Math.Max(declaredPayoffScore, mechanicEvaluation.Score);
                candidate.MechanicPayoffReason = declaredPayoffScore >= mechanicEvaluation.Score
                    ? declaredPayoffReason
                    : mechanicEvaluation.Reason;
                candidate.MechanicLethal = mechanicEvaluation.IsLethal;
                candidate.MechanicPriority = declaredPriority > mechanicEvaluation.Priority
                    ? declaredPriority
                    : mechanicEvaluation.Priority;
                candidate.MechanicPayoffEvaluated |= declaredPayoffEvaluated;
                if (ctx.Breed == PlayableBreedEnum.Roublard)
                {
                    ctx.Trace?.Info(
                        "RoublardCandidate",
                        $"spell={candidate.SpellId} target={candidate.Target?.Id ?? 0} castCell={candidate.CastCellId} moveCell={candidate.MoveCell?.Id ?? 0} accepted={mechanicEvaluation.Accepted} score={mechanicEvaluation.Score:0.0} reason={mechanicEvaluation.Reason}");
                }
                if (!mechanicEvaluation.Accepted)
                {
                    candidate.RejectionReason = mechanicEvaluation.Reason;
                    return;
                }
            }

            if (candidate.IsHeal && MissingHp(candidate.Target) <= 0)
            {
                candidate.RejectionReason = "heal target is full hp";
                return;
            }

            if (candidate.IsBuff && actions.HasBuffFromSpell(candidate.Target, candidate.SpellId))
            {
                candidate.RejectionReason = "buff already active";
                return;
            }

            if (candidate.IsSetup && !candidate.IsSummon)
            {
                candidate.FollowUpScore = Math.Max(
                    candidate.FollowUpScore,
                    EstimateSetupFollowUp(ctx, actions, candidate));
                if (candidate.IsSummon)
                    candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, EstimateSummonStandaloneValue(ctx, candidate));
                else
                    candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, EstimateSetupStandaloneValue(ctx, candidate));

                if (ctx.Breed == PlayableBreedEnum.Zobal
                    && (candidate.SpellId == 13386
                        || candidate.SpellId == 13387
                        || candidate.SpellId == 13388))
                {
                    candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, 30d);
                }

                if (candidate.FollowUpScore <= 0d)
                {
                    candidate.RejectionReason = "setup has no concrete follow-up";
                    return;
                }
            }

            // Two-turn macro-plan: a damage cast made while one of our setups
            // is live on the board completes the cycle and earns the decaying
            // payoff bonus the setup promised when it was cast.
            if (candidate.IsDamage && candidate.EstimatedDamage > 0)
            {
                var coordinator = GetTwoTurnCoordinator(ctx);
                var round = ctx.Fighter?.Fight?.TimeLine?.RoundNumber ?? 0;
                candidate.MechanicPayoffScore = Math.Max(
                    candidate.MechanicPayoffScore,
                    coordinator.EvaluateFollowUpBonus(
                        round,
                        candidate.SpellId,
                        candidate.Target != null ? candidate.Target.Id : candidate.TargetId,
                        isDamage: true));
            }

            var payoff = m_utilityPayoff.Evaluate(ctx, actions, candidate);
            candidate.UtilityPayoffScore = payoff.Score;
            candidate.UtilityPayoffReason = payoff.Reason;
            if (!payoff.Allowed)
            {
                candidate.RejectionReason = payoff.Reason;
                return;
            }

            if (!candidate.IsDamage && !candidate.IsHeal && !candidate.IsBuff && !candidate.IsDebuff
                && !candidate.IsControl && !candidate.IsSummon && !candidate.IsMovement && !candidate.IsSetup)
            {
                candidate.RejectionReason = "no concrete outcome";
            }
        }

        internal static bool ShouldRejectTargetlessDamageWithoutEnemy(
            bool hasActorTarget,
            bool isDamage,
            int damageZoneEnemyCount)
        {
            return !hasActorTarget && isDamage && damageZoneEnemyCount <= 0;
        }

        private void ScoreCandidate(
            AdventurerContext ctx,
            AdventurerCombatRole role,
            AdventurerCandidate candidate,
            IAdventurerBreedPolicy breedPolicy)
        {
            var targetLife = TargetLife(candidate);
            var usefulDamage = candidate.IsDamage
                ? Math.Min(candidate.EstimatedDamage, targetLife > 0 ? targetLife : candidate.EstimatedDamage)
                : 0;
            var missingHp = MissingHp(candidate.Target);
            if (candidate.Target == null && candidate.TargetMaxLifePoints > 0)
                missingHp = Math.Max(0, candidate.TargetMaxLifePoints - candidate.TargetLifePoints);
            var usefulHeal = Math.Min(candidate.EstimatedHeal, missingHp);
            var lethal = candidate.MechanicLethal
                || candidate.IsDamage && targetLife > 0 && candidate.EstimatedDamage >= targetLife;
            var emergencyHeal = candidate.IsHeal && LifeRatio(candidate) <= 0.35d;
            var emergencyProtection = IsProtection(candidate.Semantic) && LifeRatio(candidate) <= 0.35d;
            m_teamSynergy.Evaluate(
                ctx,
                ctx?.Fighter != null ? ctx.Fighter.Id : 0d,
                candidate);

            candidate.Priority = DeterminePriority(candidate, lethal, emergencyHeal, emergencyProtection);
            if (candidate.MechanicPriority > candidate.Priority)
                candidate.Priority = candidate.MechanicPriority;

            var scoreWithoutSightline =
                usefulDamage
                + usefulHeal * 1.2d
                + ScoreProtection(candidate, missingHp)
                + ScoreControl(candidate)
                + ScoreAreaDamage(candidate)
                + ScoreSummon(ctx, candidate)
                + (breedPolicy != null ? breedPolicy.ScoreCandidate(ctx, candidate) : 0d)
                + ScoreSetup(candidate)
                + candidate.UtilityPayoffScore
                + candidate.MechanicPayoffScore
                + candidate.TeamSynergyScore
                + ScoreMovementPolicy(ctx, candidate, breedPolicy)
                + m_aiLabProfile.GetBonus(ctx, candidate)
                + ScoreRole(role, candidate)
                + m_specialRules.GetBonus(ctx, candidate)
                - candidate.ApCost * 2d
                - candidate.MovementCost * MovementCostPenalty(candidate)
                - Overkill(candidate);
            var score = ApplySecondarySightlineScore(
                scoreWithoutSightline,
                ScoreSightlinePlacement(ctx, candidate));

            if (candidate.MovementCost == 0 && (candidate.IsDamage || candidate.IsControl || candidate.IsDebuff))
                score += 18d;

            if (lethal)
                score += 35d;
            if (emergencyHeal)
                score += 30d;
            if (emergencyProtection)
                score += 28d;

            if (NeedsEnemyEngagement(ctx))
            {
                if (candidate.IsDamage && usefulDamage > 0)
                    score += PrioritizesDirectDamage(role) ? 45d : 30d;
                else if (role == AdventurerCombatRole.Summoner && candidate.IsSummon)
                    score += 30d;
                else if (PrioritizesDirectDamage(role) && candidate.IsSummon)
                    score -= 20d;
                else if (!candidate.IsDamage || usefulDamage <= 0)
                    score -= 25d;
            }

            // A portal-routed hit is a real attack opportunity.  The portal
            // entry can force a movement route that looks unsafe to the
            // generic distance scorer, but once the candidate passed the
            // legality/safety checks it must not be discarded only because
            // that movement score is negative.
            if (candidate.IsPortalRouted && candidate.IsDamage && usefulDamage > 0d)
            {
                var minimumPortalAttackScore = usefulDamage
                    + (lethal ? 35d : 0d)
                    + 20d
                    - candidate.ApCost * 2d;
                score = Math.Max(score, minimumPortalAttackScore);
            }

            // A class module can prove that a movement-only intention is the
            // useful action for this exact snapshot (for example an Eliotrope
            // escaping onto a portal).  The generic distance policy may still
            // apply a large adjacent-enemy penalty; once the candidate has
            // passed the execution safety checks, that penalty must not make a
            // declared emergency intention disappear from the ranked pool.
            if (candidate.IsMovement
                && candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore > 0d)
            {
                var minimumMechanicMoveScore = candidate.MechanicPayoffScore
                    - candidate.MovementCost * 2d
                    + (candidate.MechanicPriority == AdventurerCandidatePriority.Emergency ? 40d : 0d);
                score = Math.Max(score, minimumMechanicMoveScore);
            }

            candidate.Score = score;
            candidate.Reason = BuildReason(candidate, lethal, emergencyHeal, emergencyProtection);
            if (Math.Abs(candidate.TeamSynergyScore) > 0.001d)
            {
                ctx?.Trace?.Info(
                    "TeamSynergy",
                    $"spell={candidate.SpellId} target={candidate.Target?.Id ?? candidate.TargetId} score={candidate.TeamSynergyScore:0.0} reason={candidate.TeamSynergyReason}");
            }
        }

        private static double ScoreMovementPolicy(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            IAdventurerBreedPolicy breedPolicy)
        {
            var movementPolicy = breedPolicy != null ? breedPolicy.MovementPolicy : null;
            return movementPolicy.ScoreCandidate(ctx, candidate);
        }

        private static AdventurerCandidatePriority DeterminePriority(AdventurerCandidate candidate, bool lethal, bool emergencyHeal, bool emergencyProtection)
        {
            if (lethal)
                return AdventurerCandidatePriority.Kill;
            if (emergencyHeal || emergencyProtection)
                return AdventurerCandidatePriority.Emergency;
            if (candidate.IsDamage && candidate.IsBuff)
                return AdventurerCandidatePriority.StrategicSetup;
            if (candidate.IsSetup && candidate.FollowUpScore >= 45d)
                return AdventurerCandidatePriority.StrongImmediate;
            if (candidate.IsDamage || candidate.IsHeal || candidate.IsBuff || candidate.IsDebuff || candidate.IsControl || candidate.IsSummon)
                return AdventurerCandidatePriority.StrongImmediate;
            if (candidate.IsSetup)
                return AdventurerCandidatePriority.Setup;
            if (candidate.IsMovement)
                return AdventurerCandidatePriority.Positioning;
            return AdventurerCandidatePriority.None;
        }

        private static bool IsLikelyLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.Target != null
                && candidate.Target.LifePoints > 0
                && candidate.EstimatedDamage >= candidate.Target.LifePoints;
        }

        private static bool IsDirectLethal(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            return targetLife > 0 && candidate.EstimatedDamage >= targetLife;
        }

        private static bool AllowsEliotropeDirectFallback(AdventurerContext ctx)
        {
            // The normal planner keeps direct damage out of the portal route
            // search. The controller owns the explicit direct fallback once
            // it has proved that no safe projected hit exists.
            return EliotropePortalController.AllowsDirectFallback(ctx);
        }

        private static double ScoreProtection(AdventurerCandidate candidate, int missingHp)
        {
            if (!IsProtection(candidate.Semantic))
                return 0d;

            return missingHp > 0 ? 24d : 10d;
        }

        private static double ScoreControl(AdventurerCandidate candidate)
        {
            if (!candidate.IsControl && !candidate.IsDebuff)
                return 0d;

            return Math.Min(30d, 8d + candidate.TargetAP + candidate.TargetMP);
        }

        private static double ScoreAreaDamage(AdventurerCandidate candidate)
        {
            if (candidate == null || !candidate.IsDamage || candidate.AreaDamageEnemyCount < 2)
                return 0d;

            return 28d + (candidate.AreaDamageEnemyCount - 2) * 18d;
        }

        private static double ScoreSummon(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (!candidate.IsSummon)
                return 0d;

            var distance = DistanceToNearestEnemy(ctx, candidate.CastCell);
            if (distance < 0)
                return 12d;
            if (distance > 8)
                return -18d;
            if (distance > 6)
                return 0d;

            return 18d + Math.Max(0, 5 - distance) * 2d;
        }

        private static double ScoreSightlinePlacement(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (candidate == null || !candidate.IsSummon || candidate.CastCell == null)
                return 0d;

            return AdventurerSightlineAdvisor.ScorePlacement(
                ctx,
                candidate.CastCell,
                AdventurerSightlinePlacementKind.PlacedActor);
        }

        internal static double ApplySecondarySightlineScore(double baseScore, double sightlineScore)
        {
            // Sightline quality only orders candidates which were already
            // useful. It cannot make a useless summon legal, nor remove the
            // only otherwise-useful blocking placement from the candidate pool.
            if (baseScore < MinimumPositiveScore)
                return baseScore;

            return Math.Max(MinimumPositiveScore, baseScore + sightlineScore);
        }

        private static double EstimateSummonStandaloneValue(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null || !candidate.IsSummon || !CanAddSummon(ctx))
                return 0d;

            var profile = AdventurerAiLabRuntimeProfile.Instance.Get(ctx, candidate.SpellId);
            if (profile == null)
                return ctx.Breed == PlayableBreedEnum.Osamodas ? 20d : 12d;

            var value = Math.Max(12d, Math.Min(30d, profile.Score / 2d));
            if (profile.HasAny("SummonDamage"))
                value += 10d;
            if (profile.HasAny("SummonHeal"))
                value += 8d;
            if (profile.HasAny("SummonPositioning"))
                value += 6d;
            if (profile.HasAny("SummonApDebuff", "SummonMpDebuff", "SummonInfectedState", "SummonSupport"))
                value += 8d;

            var distance = DistanceToNearestEnemy(ctx, candidate.CastCell);
            if (distance > 8)
                return 0d;
            if (distance > 6)
                value *= 0.4d;
            else if (distance > 4)
                value *= 0.75d;

            return Math.Min(45d, value);
        }

        private double EstimateSetupStandaloneValue(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null || candidate.Semantic == null)
                return 0d;

            var value = 0d;
            var semantic = candidate.Semantic;
            var profile = m_aiLabProfile.Get(ctx, candidate.SpellId);

            if (profile != null
                && profile.HasAny("Buff", "PowerBuff", "RangeBuff", "Protection", "Setup", "Support"))
            {
                value = Math.Max(value, Math.Min(35d, Math.Max(10d, profile.Score * 0.5d)));
            }

            if (candidate.IsBuff && TargetsAlly(ctx, candidate.Target))
            {
                if (semantic.HasCapability(SpellCapability.BuffsAp))
                    value += 22d;
                if (semantic.HasCapability(SpellCapability.BuffsDamage))
                    value += 16d;
                if (semantic.HasCapability(SpellCapability.BuffsRange))
                    value += 12d;
                if (semantic.HasCapability(SpellCapability.BuffsMp))
                    value += 10d;
                if (semantic.HasCapability(SpellCapability.BuffsCritical))
                    value += 8d;
                if (semantic.HasCapability(SpellCapability.Invisibility))
                    value += 10d;
            }

            if (semantic.HasCapability(SpellCapability.AppliesState) && semantic.TargetsSelf)
                value += 8d;

            return Math.Min(45d, value);
        }

        private static double ScoreSetup(AdventurerCandidate candidate)
        {
            return candidate.IsSetup ? Math.Min(30d, candidate.FollowUpScore * 0.4d) : 0d;
        }

        private static double ScoreRole(AdventurerCombatRole role, AdventurerCandidate candidate)
        {
            switch (role)
            {
                case AdventurerCombatRole.Healer:
                    return candidate.IsHeal ? 35d : IsProtection(candidate.Semantic) ? 20d : 0d;
                case AdventurerCombatRole.Support:
                    return candidate.IsBuff || IsProtection(candidate.Semantic) ? 20d : 0d;
                case AdventurerCombatRole.Controller:
                    return candidate.IsControl || candidate.IsDebuff || candidate.IsMovement ? 18d : 0d;
                case AdventurerCombatRole.Summoner:
                    return candidate.IsSummon ? 24d : 0d;
                case AdventurerCombatRole.Tank:
                case AdventurerCombatRole.MeleeBruiser:
                    return candidate.IsDamage ? 10d : 0d;
                case AdventurerCombatRole.RangedDamage:
                case AdventurerCombatRole.DamageDealer:
                    return candidate.IsDamage ? 18d : 0d;
                default:
                    return 0d;
            }
        }

        private static double Overkill(AdventurerCandidate candidate)
        {
            if (!candidate.IsDamage)
                return 0d;

            var targetLife = TargetLife(candidate);
            // A lethal action is always a valid positive outcome.  Penalising
            // its excess damage could make the score negative when the target
            // was already low, which made the common planner prefer a
            // positioning-only turn over killing the target immediately.
            if (targetLife > 0 && candidate.EstimatedDamage >= targetLife)
                return 0d;

            return targetLife <= 0 ? 0d : Math.Max(0, candidate.EstimatedDamage - targetLife) * 0.25d;
        }

        private static double MovementCostPenalty(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 8d;

            if (candidate.IsDamage || candidate.IsControl || candidate.IsDebuff)
                return 13d;
            if (candidate.IsHeal || candidate.IsBuff || IsProtection(candidate.Semantic))
                return 9d;

            return 7d;
        }

        private static int MissingHp(FightActor actor)
        {
            return actor == null ? 0 : Math.Max(0, actor.MaxLifePoints - actor.LifePoints);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }

        private static double LifeRatio(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 1d;

            if (candidate.Target != null)
                return LifeRatio(candidate.Target);

            return candidate.TargetMaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, candidate.TargetLifePoints / (double)candidate.TargetMaxLifePoints));
        }

        private static int TargetLife(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0;

            return candidate.Target != null ? candidate.Target.LifePoints : candidate.TargetLifePoints;
        }

        private static bool IsSetup(SpellSemantic semantic)
        {
            return semantic != null
                && !semantic.IsAttack
                && !semantic.IsHeal
                && !semantic.IsControl
                && !semantic.IsDebuff
                && !IsProtection(semantic)
                           && (semantic.IsBuff || semantic.HasCapability(SpellCapability.PlacesGlyph)
                               || semantic.HasCapability(SpellCapability.PlacesTrap)
                               || semantic.HasCapability(SpellCapability.AppliesState)
                               || semantic.HasCapability(SpellCapability.TriggerBuff));
        }

        internal static bool IsSpecialSetup(SpellSemantic semantic, bool directDamage)
        {
            if (semantic == null
                || directDamage
                || semantic.IsHeal
                || semantic.IsControl
                || semantic.IsDebuff
                || IsProtection(semantic))
                return false;

            return IsCellTargetedSpell(semantic)
                || semantic.HasCapability(SpellCapability.TriggerBuff)
                || semantic.HasCapability(SpellCapability.CastAnotherSpell)
                || semantic.Specials.Any();
        }

        private static bool IsCellTargetedSpell(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.IsSummon
                    || semantic.HasCapability(SpellCapability.SummonsCreature)
                    || semantic.HasCapability(SpellCapability.CreatesDouble)
                    || semantic.HasCapability(SpellCapability.PlacesGlyph)
                    || semantic.HasCapability(SpellCapability.PlacesTrap));
        }

        internal static bool ShouldKeepZeroRangeSelfSpellActorTargeted(
            SpellSemantic semantic,
            int minRange,
            int maxRange)
        {
            // A range-0 spell that can target the caster is cast on the actor's
            // current cell. Some 2.73 spells (for example Forgelance Holmgang)
            // also place a glyph/aura as a rider effect. Treating the rider as
            // a free-cell placement invents an impossible move-to-cast plan:
            // after moving, the caster necessarily occupies that same cell.
            return semantic != null
                && semantic.TargetsSelf
                && minRange == 0
                && maxRange == 0;
        }

        private static bool IsCellTargetedCandidate(AdventurerCandidate candidate)
        {
            return candidate != null
                && (candidate.IsSummon
                    || IsCellTargetedSpell(candidate.Semantic)
                    || IsSelfCenteredDamageCandidate(candidate));
        }

        private static bool IsSelfCenteredDamageCandidate(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && AdventurerActions.IsSelfCenteredDamageSpell(candidate.Semantic);
        }

        internal static bool ShouldUseExplicitAreaCastCell(AdventurerCandidate candidate)
        {
            return candidate != null
                && ShouldUseExplicitAreaCastCell(
                    candidate.Target != null,
                    candidate.CastCell,
                    candidate.Semantic);
        }

        internal static bool ShouldUseExplicitAreaCastCell(
            bool hasActorTarget,
            Cell castCell,
            SpellSemantic semantic)
        {
            return hasActorTarget
                && castCell != null
                && UsesAreaCastCellSearch(semantic);
        }

        private static bool IsOsamodasOwnedSummonUtility(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Breed != PlayableBreedEnum.Osamodas
                || ctx.Fighter == null
                || candidate?.Target == null
                || !IsOwnedOsamodasSummonTarget(ctx, candidate.Target))
            {
                return false;
            }

            // These are the current 2.73 summon-targeted support spells. Keep
            // damage/sacrifice variants out of this normalization path so a
            // real offensive outcome is not silently downgraded to a buff.
            return candidate.SpellId == 12554 // Piqûre Motivante
                || candidate.SpellId == 12559 // Résistance Naturelle
                || candidate.SpellId == 12564 // Rappel
                || candidate.SpellId == 12606 // Baume Protecteur
                || candidate.SpellId == 12617 // Relais
                || candidate.SpellId == 12618 // Favoritisme
                || candidate.SpellId == 12619 // Remplacement
                || candidate.SpellId == 18535; // Tandem Animal
        }

        private static bool IsOwnedOsamodasSummonTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null
                || target == null
                || target == ctx.Fighter
                || target.Summoner == null)
            {
                return false;
            }

            return target.Summoner == ctx.Fighter
                || ctx.Fighter.Summoner != null && target.Summoner == ctx.Fighter.Summoner
                || target.Summoner.Summoner != null && target.Summoner.Summoner == ctx.Fighter;
        }

        private static bool IsNonOffensiveSupportMove(AdventurerCandidate candidate)
        {
            return candidate != null
                && !candidate.IsDamage
                && !candidate.IsControl
                && !candidate.IsDebuff
                && !candidate.IsSummon
                && !candidate.IsSetup;
        }

        private static bool HasDamageBuffPayload(AdventurerCandidate candidate)
        {
            return candidate?.Semantic != null
                && candidate.Semantic.Buffs.Any(buff => buff != null
                    && (buff.Type == SpellBuffType.DamagePercent || buff.Type == SpellBuffType.Damage)
                    && buff.Value > 0);
        }

        private static bool BreedHasProvenBoostModule(PlayableBreedEnum breed)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Iop:
                case PlayableBreedEnum.Ecaflip:
                case PlayableBreedEnum.Pandawa:
                case PlayableBreedEnum.Zobal:
                case PlayableBreedEnum.Sacrieur:
                case PlayableBreedEnum.Steamer:
                case PlayableBreedEnum.Sadida:
                case PlayableBreedEnum.Osamodas:
                case PlayableBreedEnum.Roublard:
                case PlayableBreedEnum.Eliotrope:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Iop-contract check shared by every breed without its own burst
        /// module: keep the self boost only when casting it and then the best
        /// dominant direct hit from the current cell projects strictly more
        /// damage than the best simple hit with the full AP budget.
        /// </summary>
        private static bool BoostBeatsSimpleHit(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate boost)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null || boost?.Semantic == null)
                return false;

            var boostCost = Math.Max(0, boost.ApCost);
            var remainingAp = Math.Max(0, fighter.AP - boostCost);
            var flatDamage = 0d;
            var damagePercent = 0d;
            foreach (var buff in boost.Semantic.Buffs.Where(entry => entry != null))
            {
                if (buff.Type == SpellBuffType.DamagePercent
                    || buff.Type == SpellBuffType.Damage && buff.IsPercent)
                {
                    damagePercent += Math.Max(0, buff.Value);
                }
                else if (buff.Type == SpellBuffType.Damage)
                {
                    flatDamage += Math.Max(0, buff.Value);
                }
            }

            var boostedDamage = 0d;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    || facts.Semantic.ApCost > remainingAp)
                {
                    continue;
                }

                foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
                {
                    if (actions.FindCastPlan(facts.SpellId, enemy) == null)
                        continue;

                    var baseDamage = (double)AdventurerDamageEstimator.Estimate(
                        facts.Semantic,
                        fighter,
                        enemy);
                    var effectCount = Math.Max(1, facts.Semantic.Damages.Count);
                    boostedDamage = Math.Max(
                        boostedDamage,
                        (baseDamage + flatDamage * effectCount) * (1d + damagePercent / 100d));
                }
            }

            var simpleDamage = 0d;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    || facts.Semantic.ApCost > fighter.AP)
                {
                    continue;
                }

                foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
                {
                    if (actions.FindCastPlan(facts.SpellId, enemy) == null)
                        continue;

                    simpleDamage = Math.Max(
                        simpleDamage,
                        AdventurerDamageEstimator.Estimate(facts.Semantic, fighter, enemy));
                }
            }

            return boostedDamage > simpleDamage + 0.001d;
        }

        private static bool IsReliableChainCandidate(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            return candidate.IsDamage
                || candidate.IsHeal
                || candidate.IsSummon
                || (candidate.IsSetup && candidate.FollowUpScore > 0d)
                || (candidate.IsBuff && !candidate.IsSetup && MissingHp(candidate.Target) > 0)
                || (IsProtection(candidate.Semantic) && LifeRatio(candidate) <= 0.85d);
        }

        private static bool IsHostileMovement(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.TargetsEnemies
                && (semantic.HasCapability(SpellCapability.Pushes)
                    || semantic.HasCapability(SpellCapability.Pulls)
                    || semantic.HasCapability(SpellCapability.Attracts)
                    || semantic.HasCapability(SpellCapability.Repels)
                    || semantic.HasCapability(SpellCapability.SwitchesPosition));
        }

        private static bool IsEnemyTargetedUtilityBuff(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.TargetsEnemies
                && semantic.IsBuff
                && (semantic.HasCapability(SpellCapability.AppliesState)
                    || semantic.HasCapability(SpellCapability.Dispels)
                    || semantic.HasCapability(SpellCapability.Pushes)
                    || semantic.HasCapability(SpellCapability.Pulls)
                    || semantic.HasCapability(SpellCapability.Attracts)
                    || semantic.HasCapability(SpellCapability.Repels)
                    || semantic.HasCapability(SpellCapability.SwitchesPosition));
        }

        private static bool TargetsEnemy(AdventurerContext ctx, FightActor target)
        {
            if (ctx == null || target == null)
                return false;

            if (ctx.Fighter != null)
                return target.Team != ctx.Fighter.Team;

            return ctx.Enemies != null && ctx.Enemies.Contains(target);
        }

        private static bool TargetsAlly(AdventurerContext ctx, FightActor target)
        {
            if (ctx == null || target == null)
                return false;

            if (ctx.Fighter != null)
                return target.Team == ctx.Fighter.Team;

            return ctx.Allies != null && ctx.Allies.Contains(target);
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        private static string BuildReason(AdventurerCandidate candidate, bool lethal, bool emergencyHeal, bool emergencyProtection)
        {
            var movementReason = !string.IsNullOrWhiteSpace(candidate.MovementReason)
                ? " final_cell=" + candidate.MovementReason
                : string.Empty;

            if (emergencyHeal)
                return "emergency useful heal" + movementReason;
            if (emergencyProtection)
                return "emergency useful protection" + movementReason;
            if (lethal)
                return "lethal damage" + movementReason;
            if (candidate.IsDamage && candidate.AreaDamageEnemyCount >= 2)
            {
                var detail = !string.IsNullOrWhiteSpace(candidate.UtilityPayoffReason)
                    ? " " + candidate.UtilityPayoffReason
                    : string.Empty;
                return "aoe_hits=" + candidate.AreaDamageEnemyCount + detail + movementReason;
            }
            if (!string.IsNullOrWhiteSpace(candidate.UtilityPayoffReason))
                return candidate.UtilityPayoffReason + movementReason;
            if (candidate.IsDamage)
                return "best useful damage" + movementReason;
            if (candidate.IsHeal)
                return "best useful heal" + movementReason;
            if (candidate.IsControl || candidate.IsDebuff)
                return "best useful control" + movementReason;
            if (candidate.IsBuff)
                return "best useful buff" + movementReason;
            if (candidate.IsSummon)
                return "best useful summon" + movementReason;
            if (candidate.IsSetup)
                return "setup with payoff" + movementReason;
            return "best positive action" + movementReason;
        }

        private static double EstimateSetupFollowUp(AdventurerContext ctx, AdventurerActions actions, AdventurerCandidate setup)
        {
            if (ctx == null || actions == null || setup == null)
                return 0d;

            // Two-turn macro-plan: remember this setup so the follow-up casts
            // of the next turns earn the decaying payoff bonus. The memory is
            // per-fight state, so a replan in the same turn keeps the intent.
            var coordinator = GetTwoTurnCoordinator(ctx);
            var round = ctx.Fighter?.Fight?.TimeLine?.RoundNumber ?? 0;
            coordinator.RememberSetup(
                round,
                setup.SpellId,
                setup.Target != null ? setup.Target.Id : setup.TargetId,
                setup.FollowUpScore,
                setup.Score,
                "two_turn_setup");

            var remainingAp = Math.Max(0, (ctx.Fighter != null ? ctx.Fighter.AP : 12) - setup.ApCost);
            var best = 0d;
            var breedPolicy = AdventurerBreedPolicyRegistry.Instance.Resolve(ctx.Breed);

            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts == null || facts.Semantic == null || facts.SpellId == setup.SpellId)
                    continue;

                if (facts.Semantic.ApCost > remainingAp || IsSetup(facts.Semantic))
                    continue;

                if (facts.Semantic.IsSummon)
                {
                    if (!CanAddSummon(ctx))
                        continue;

                    foreach (var cell in SelectFreeCellsForCellSpell(ctx, breedPolicy, facts.SpellId, facts.Semantic))
                    {
                        if (actions.FindCastPlanOnCell(facts.SpellId, cell) == null)
                            continue;

                        best = Math.Max(best, 18d);
                    }

                    continue;
                }

                foreach (var target in SelectTargets(ctx, breedPolicy, facts.SpellId, facts.Semantic))
                {
                    if (target == null || actions.FindCastPlan(facts.SpellId, target) == null)
                        continue;

                    if (facts.Semantic.TotalAverageDamage > 0 && actions.WouldHitAlly(facts.SpellId, target.Cell))
                        continue;

                    if (facts.Semantic.IsHeal && MissingHp(target) <= 0)
                        continue;

                    if (facts.Semantic.IsBuff && actions.HasBuffFromSpell(target, facts.SpellId))
                        continue;

                    best = Math.Max(best, EstimateImmediateValue(facts.Semantic, target));
                }
            }

            return best;
        }

        private static List<AdventurerCandidate> ApplyUtilityDamageGate(
            AdventurerContext ctx,
            List<AdventurerCandidate> scored)
        {
            if (scored == null || scored.Count == 0)
                return scored ?? new List<AdventurerCandidate>();

            var bestDamage = scored
                .Where(candidate => candidate != null
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0
                    && candidate.Priority != AdventurerCandidatePriority.Emergency)
                .OrderByDescending(candidate => candidate.Score)
                .FirstOrDefault();
            if (bestDamage == null)
                return scored;

            foreach (var utility in scored
                .Where(candidate => candidate != null
                    && candidate != bestDamage
                               && AdventurerUtilityPayoffEvaluator.IsUtility(candidate)
                               && !IsBreedPressureSetup(ctx, candidate)
                               && candidate.Priority != AdventurerCandidatePriority.Emergency
                    && candidate.Priority != AdventurerCandidatePriority.Kill
                    && candidate.Priority != AdventurerCandidatePriority.BombWall))
            {
                if (utility.Score < bestDamage.Score + UtilityMustBeatDamageBy)
                    utility.RejectionReason = "utility payoff is weaker than damage";
            }

            return scored
                .Where(candidate => candidate != null && !candidate.IsRejected)
                .ToList();
        }

        private static double EstimateImmediateValue(SpellSemantic semantic, FightActor target)
        {
            if (semantic == null)
                return 0d;

            var value = (double)Math.Min(semantic.TotalAverageDamage, target != null ? target.LifePoints : semantic.TotalAverageDamage);
            value += Math.Min(semantic.TotalAverageHeal, target != null ? MissingHp(target) : semantic.TotalAverageHeal) * 1.2d;

            if (semantic.IsControl || semantic.IsDebuff)
                value += 12d;
            if (semantic.IsBuff && !IsSetup(semantic))
                value += 10d;
            if (IsProtection(semantic))
                value += target != null && LifeRatio(target) <= 0.35d ? 24d : 10d;

            return value;
        }

        private static TwoTurnPlanCoordinator GetTwoTurnCoordinator(AdventurerContext ctx)
        {
            return ctx?.Brain?.GetOrCreateFightState(
                TwoTurnPlanCoordinator.FightStateKey,
                () => new TwoTurnPlanCoordinator());
        }

        private static bool CanAddSummon(AdventurerContext ctx)
        {
            return ctx == null || ctx.Fighter == null || ctx.Fighter.CanSummon();
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx == null || cell == null || ctx.Enemies == null)
                return -1;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? -1 : distances.Min();
        }

        private static int DistanceToNearestEnemyOrMax(AdventurerContext ctx, Cell cell)
        {
            var distance = DistanceToNearestEnemy(ctx, cell);
            return distance < 0 ? int.MaxValue : distance;
        }

        private static int DistanceFromFighter(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Position == null || cell == null)
                return -1;

            return (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell));
        }

    }
}

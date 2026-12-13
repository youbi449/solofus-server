using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Owns the Forgelance 2.73 Lance loop. The board is the source of truth:
    /// an alive owned monster 7139 means that the Lance is deployed and can be
    /// used as the remote center for disarmed payoffs or recalled by a legal
    /// recall spell. No client-only Disarmed state id is required here.
    /// </summary>
    public sealed class ForgelanceMechanicAdvisor : IReplanSafeMechanicAdvisor, IWholeTurnMechanicAdvisor
    {
        // The deployed Lance is a real owned monster (7139), not a state: the
        // board is the source of truth for "the Lance exists". Exposed to the
        // combat-runtime oracle so certification can assert the summoned
        // entity instead of the advisor's spell lists.
        internal const int LanceMonsterId = 7139;

        private const int Epilogue = 23801;
        private const int Oriflamme = 23828;
        private const int Chevalerie = 23826;
        private const int Degagement = 23743;
        private const int Muspel = 23750;
        private const int Renommee = 23319;
        private const int LanceAIncendie = 23263;
        private const int EpieuSismique = 23720;
        private const int Maelstrom = 23747;
        private const int JavelineDeMyr = 23734;
        private const int LanceCyclone = 23729;
        private const int LanceDuLac = 23432;
        private const int JavelotFoudre = 23392;
        private const int Jormun = 23268;

        // Lance-centered payoffs, alternate profile first then base profile.
        // BotCharacter only ever learns the base side of each pair, so an
        // alternate-only list is unreachable for a companion: Fire and Air
        // could never cash out a live Lance and fell back to recall every
        // turn. Fer Rouge (23756) is tried before Moulin Rouge (23755): it is
        // the loop payoff that (re)plants a free cell and boosts the Lance
        // Incendiaire damage, so a live Lance should cash out through it
        // first; the base Estoc Brûlant (23754) keeps that cash-out available
        // without the alternate loadout.
        private static readonly int[] FireLancePayoffs = { 23756, 23755, 23754, 23747 };
        private static readonly int[] EarthLancePayoffs = { 23738, 23736 };
        private static readonly int[] AirLancePayoffs = { 23742, 24219, 23743, 23741, 23729 };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Forgelance;

        public bool ShouldUseWholeTurnProposal(
            AdventurerCandidate proposal,
            AdventurerTurnPlan bestSimplePlan)
        {
            if (proposal == null)
                return false;

            var simpleLethal = bestSimplePlan?.Actions.Any(action =>
                action != null
                && action.IsDamage
                && (action.MechanicLethal
                    || action.Priority == AdventurerCandidatePriority.Kill
                    || action.TargetLifePoints > 0
                    && action.EstimatedDamage >= action.TargetLifePoints)) == true;
            var proposalLethal = proposal.MechanicLethal
                || proposal.Priority == AdventurerCandidatePriority.Kill
                || proposal.TargetLifePoints > 0
                && proposal.EstimatedDamage >= proposal.TargetLifePoints;
            if (simpleLethal && !proposalLethal)
                return false;

            // Establishing the Lance is a real dependency: the remote payoff
            // cannot legally exist until Epilogue/Oriflamme has changed the
            // live board. Keep that setup atomic, then replan immediately from
            // the observed summon. A recall proposal uses Epilogue too, but is
            // not a summon and has already been gated by TryUsefulRecall.
            if ((proposal.SpellId == Epilogue && proposal.IsSummon)
                || proposal.SpellId == Oriflamme)
            {
                return proposal.PlannedFollowUpSpellId > 0;
            }

            // Lance-centered payoffs and deliberate recalls are already
            // geometry/pressure-gated by this advisor. Keeping them atomic
            // prevents the generic pool from replacing the required Lance
            // cell with a superficially higher-scoring direct cast.
            return true;
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            // Parade is a self defensive stance whose best-element damage is a
            // triggered melee retaliation, not an immediate attack.  Waiting
            // until a deployed Lance was already "stranded" made this learned
            // spell effectively unreachable even when an enemy was about to
            // enter melee.  The class policy owns the concrete pressure gate;
            // attempt the stance as soon as that gate is satisfied.
            if (ForgelanceAdventurerPolicy.ShouldUseParade(ctx)
                && TryExecuteParade(ctx, actions))
            {
                return true;
            }

            var lance = FindOwnedLance(ctx);
            if (lance?.Cell != null)
            {
                if (TryLanceCenteredPayoff(ctx, actions, lance))
                    return true;

                if (TryUsefulRecall(ctx, actions, lance))
                    return true;

                return false;
            }

            return TryEstablishLance(ctx, actions);
        }

        private static bool TryExecuteParade(AdventurerContext ctx, AdventurerActions actions)
        {
            var plan = actions.FindCastPlan(ForgelanceAdventurerPolicy.Parade, ctx.Fighter);
            if (plan == null || plan.MovementCost != 0)
                return false;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                ctx.Fighter,
                "advisor: forgelance Parade under immediate melee pressure");
            ApplyParadeDefensivePayoff(candidate);
            return actions.Execute(candidate);
        }

        internal static void ApplyParadeDefensivePayoff(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return;

            // The raw contract sees Parade's best-element retaliation as a
            // triggered hostile payload and cannot infer the useful self
            // defense.  At this point the owner already proved an immediate
            // melee threat, so record the real 2.73 payoff on the candidate:
            // next-melee damage reduction, retaliation/push and Lance recall.
            candidate.IsBuff = true;
            candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
            candidate.ExpectedPayoff = 52d;
            candidate.MechanicPayoffScore = 52d;
            candidate.MechanicPayoffReason = "Parade protects the next melee hit, retaliates and recalls the Lance";
            candidate.MechanicPayoffEvaluated = true;
            candidate.AbandonCondition = "enemy is no longer an immediate melee threat";
            candidate.ContractOutcome = new AdventurerContractOutcome(
                true,
                "forgelance Parade self defense verified under immediate melee pressure");
        }

        private static SummonedMonster FindOwnedLance(AdventurerContext ctx)
        {
            return FindOwnedLances(ctx)
                .OrderBy(summon => summon.Id)
                .FirstOrDefault();
        }

        private static IEnumerable<SummonedMonster> FindOwnedLances(AdventurerContext ctx)
        {
            return (ctx?.Fighter?.Summons ?? Enumerable.Empty<FightActor>())
                .OfType<SummonedMonster>()
                .Where(summon => summon != null
                    && summon.IsAlive()
                    && summon.Cell != null
                    && summon.Summoner == ctx.Fighter
                    && summon.Monster != null
                    && summon.Monster.MonsterId == LanceMonsterId);
        }

        private static int CountPlantedLances(AdventurerContext ctx)
        {
            return FindOwnedLances(ctx).Count();
        }

        private static bool TryEstablishLance(AdventurerContext ctx, AdventurerActions actions)
        {
            var target = actions.SelectBestEnemy();
            if (target?.Cell == null)
                return false;

            // Fire/Air base profiles already carry damage spells that create
            // the Lance themselves. Their alternate counterparts are the
            // Lance-centered payoffs below, so requiring one of those variant
            // IDs before establishing the Lance made the base profiles blind
            // to their real 2.73 setup route.
            if (TryDirectLanceEstablisher(ctx, actions, target))
                return true;

            foreach (var cell in FindLancePlacementCells(ctx, target, 2))
            {
                var followUpSpellId = FindConcreteLanceSetupFollowUp(ctx, actions, target, cell, Epilogue);
                if (followUpSpellId <= 0)
                    continue;

                var plan = actions.FindCastPlanOnCell(Epilogue, cell);
                if (plan == null)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    null,
                    $"advisor: forgelance establish lance near target for #{followUpSpellId}");
                candidate.IsSetup = true;
                candidate.IsSummon = true;
                candidate.RequiresImmediateReplan = true;
                candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
                candidate.FollowUpScore = 38d;
                candidate.ExpectedPayoff = 38d;
                candidate.PlannedSetupSpellId = Epilogue;
                candidate.PlannedFollowUpSpellId = followUpSpellId;
                candidate.PlannedSetupApCost = GetApCost(ctx, Epilogue);
                candidate.PlannedFollowUpApCost = GetApCost(ctx, followUpSpellId);
                candidate.ReservedAp = candidate.PlannedFollowUpApCost;
                candidate.AbandonCondition = "abandon lance setup if the target moved away or the elemental payoff is no longer legal";
                if (actions.Execute(candidate))
                {
                    ctx.Trace.Info(
                        "Forgelance",
                        $"lance established cell={cell.Id} followup=#{followUpSpellId}");
                    return true;
                }
            }

            if (!IsUnderPressure(ctx) || !actions.IsSpellKnown(Oriflamme))
                return false;

            foreach (var cell in FindLancePlacementCells(ctx, target, 2))
            {
                var plan = actions.FindCastPlanOnCell(Oriflamme, cell);
                if (plan == null)
                    continue;

                var followUp = FindConcreteLanceSetupFollowUp(ctx, actions, target, cell, Oriflamme);
                if (followUp <= 0)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    null,
                    $"advisor: forgelance defensive oriflamme with payoff #{followUp}");
                candidate.IsSetup = true;
                candidate.IsSummon = true;
                candidate.IsBuff = true;
                candidate.RequiresImmediateReplan = true;
                candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
                candidate.FollowUpScore = 34d;
                candidate.ExpectedPayoff = 34d;
                candidate.PlannedSetupSpellId = Oriflamme;
                candidate.PlannedFollowUpSpellId = followUp;
                candidate.PlannedSetupApCost = GetApCost(ctx, Oriflamme);
                candidate.PlannedFollowUpApCost = GetApCost(ctx, followUp);
                candidate.ReservedAp = candidate.PlannedFollowUpApCost;
                candidate.AbandonCondition = "abandon Oriflamme if pressure clears or the follow-up becomes illegal";
                if (actions.Execute(candidate))
                    return true;
            }

            return false;
        }

        private static bool TryDirectLanceEstablisher(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            foreach (var spellId in GetDirectLanceEstablishers(ctx.DominantElement).Where(actions.IsSpellKnown))
            {
                // The Water establishers summon on the selected cell. Casting
                // them on an occupied enemy cell therefore cannot establish
                // the Lance even when the damage portion would otherwise be
                // attractive. Prefer a free nearby cell whose real damage zone
                // still contains an enemy, so the setup has an immediate
                // elemental payoff and the summon cell stays legal.
                if (ctx.DominantElement == AdventurerElement.Water)
                {
                    foreach (var cell in FindLancePlacementCells(ctx, target, 2))
                    {
                        var nearbyEnemies = actions.GetDamageZoneEnemies(spellId, cell);
                        if (nearbyEnemies.Count == 0)
                            continue;

                        var cellPlan = actions.FindCastPlanOnCell(spellId, cell);
                        if (cellPlan == null)
                            continue;

                        var cellCandidate = AdventurerMechanicExecution.ToCandidate(
                            actions,
                            cellPlan,
                            null,
                            $"advisor: forgelance establish Water lance directly with #{spellId} on free payoff cell",
                            isDamage: true);
                        cellCandidate.IsSummon = true;
                        cellCandidate.RequiresImmediateReplan = true;
                        cellCandidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                        cellCandidate.ExpectedPayoff = 34d + nearbyEnemies.Count * 8d;
                        cellCandidate.MechanicPayoffScore = cellCandidate.ExpectedPayoff;
                        cellCandidate.MechanicPayoffReason = $"{nearbyEnemies.Count} enemy/enemies in Water lance setup zone";
                        cellCandidate.MechanicPayoffEvaluated = true;
                        cellCandidate.ContractOutcome = new AdventurerContractOutcome(
                            true,
                            "forgelance Water lance setup verified on free cell with immediate enemy payoff");
                        cellCandidate.AbandonCondition = "abandon Water lance setup if no free payoff cell remains legal";
                        if (actions.Execute(cellCandidate))
                            return true;
                    }
                }

                if (spellId == Maelstrom)
                {
                    var placements = FindLancePlacementCells(ctx, target, 4)
                        .Select(cell => new
                        {
                            Cell = cell,
                            Plan = actions.FindCastPlanOnCell(spellId, cell)
                        })
                        .Where(entry => entry.Plan != null)
                        .Select(entry => new
                        {
                            entry.Cell,
                            entry.Plan,
                            Enemies = actions.GetDamageZoneEnemies(
                                spellId,
                                entry.Cell,
                                entry.Plan.MoveCell)
                        })
                        .OrderByDescending(entry => entry.Enemies.Count > 0)
                        .ToArray();
                    foreach (var placement in placements)
                    {
                        var nearbyEnemies = placement.Enemies;
                        var cellCandidate = AdventurerMechanicExecution.ToCandidate(
                            actions,
                            placement.Plan,
                            null,
                            nearbyEnemies.Count > 0
                                ? "advisor: forgelance establish Fire lance with Maelstrom on verified damage cell"
                                : "advisor: forgelance establish Fire lance with Maelstrom summon-only cell",
                            isDamage: nearbyEnemies.Count > 0);
                        ApplyMaelstromObservedPayoff(cellCandidate, nearbyEnemies.Count);

                        cellCandidate.AbandonCondition = "abandon Maelstrom lance setup if no legal free setup cell remains";
                        if (actions.Execute(cellCandidate))
                            return true;
                    }

                    continue;
                }

                var plan = actions.FindCastPlan(spellId, target);
                if (plan == null)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    target,
                    $"advisor: forgelance establish lance directly with #{spellId}",
                    isDamage: true);
                candidate.IsSummon = true;
                candidate.RequiresImmediateReplan = true;
                candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                candidate.ExpectedPayoff = Math.Max(candidate.EstimatedDamage, 34d);
                candidate.AbandonCondition = "abandon direct lance setup if the target or cast geometry becomes illegal";
                if (actions.Execute(candidate))
                    return true;
            }

            return false;
        }

        internal static void ApplyMaelstromObservedPayoff(
            AdventurerCandidate candidate,
            int damageZoneEnemyCount)
        {
            if (candidate == null)
                return;

            candidate.IsSummon = true;
            candidate.IsSetup = true;
            candidate.RequiresImmediateReplan = true;
            candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
            candidate.MechanicPayoffEvaluated = true;

            if (damageZoneEnemyCount > 0)
            {
                candidate.IsDamage = true;
                candidate.ExpectedPayoff = 34d + damageZoneEnemyCount * 8d;
                candidate.MechanicPayoffScore = candidate.ExpectedPayoff;
                candidate.MechanicPayoffReason = $"{damageZoneEnemyCount} enemy/enemies in Maelstrom setup zone";
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "forgelance Maelstrom lance setup verified with immediate enemy payoff");
                return;
            }

            // Maelstrom is still a valid Lance establisher on a legal free
            // cell, but without a live enemy in its damage zone this proposal
            // is setup-only. Do not let the raw semantic manufacture damage
            // value that the executor would not observe.
            candidate.IsDamage = false;
            candidate.EstimatedDamage = 0;
            candidate.ExpectedPayoff = 24d;
            candidate.MechanicPayoffScore = 24d;
            candidate.MechanicPayoffReason = "Maelstrom establishes the Lance without immediate damage";
        }

        private static bool TryLanceCenteredPayoff(
            AdventurerContext ctx,
            AdventurerActions actions,
            SummonedMonster lance)
        {
            foreach (var spellId in GetLancePayoffs(ctx.DominantElement).Where(actions.IsSpellKnown))
            {
                // Jormun is the Water exception to the other Lance payoffs:
                // its target is an enemy, not the Lance cell. The live spell
                // contract targets A and the Lance is resolved by the
                // effect package. Treating the Lance as the cast target made
                // GetDamageZoneEnemies inspect an empty P1 and silently
                // disabled the Water remote attack.
                if (spellId == Jormun)
                {
                    if (TryExecuteJormunAgainstEnemy(
                        ctx,
                        actions,
                        lance,
                        "advisor: forgelance lance-lined Water Jormun payoff"))
                        return true;

                    continue;
                }

                var nearbyEnemies = actions.GetDamageZoneEnemies(spellId, lance.Cell)
                    .OrderBy(enemy => enemy.LifePoints)
                    .ThenBy(enemy => enemy.Id)
                    .ToArray();
                if (nearbyEnemies.Length == 0)
                    continue;

                var plan = actions.FindCastPlanOnCell(spellId, lance.Cell);
                if (plan == null || plan.MovementCost != 0)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    null,
                    $"advisor: forgelance lance-centered {ctx.DominantElement} payoff",
                    isDamage: true);
                candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                candidate.ExpectedPayoff = 45d + nearbyEnemies.Length * 8d;
                candidate.MechanicPayoffScore = candidate.ExpectedPayoff;
                candidate.MechanicPayoffReason = $"{nearbyEnemies.Length} enemy/enemies around Lance";
                candidate.MechanicPayoffEvaluated = true;
                // These spells are cast on the owned Lance cell while their
                // damage is resolved around the Lance by the Forgelance
                // runtime mechanic. The generic target-mask contract only
                // sees the summon on the cast cell, so preserve the concrete
                // board payoff already proved above.
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "forgelance lance-centered payoff verified around owned Lance");
                candidate.RequiresImmediateReplan = spellId == Degagement;
                candidate.AbandonCondition = "abandon remote payoff if no enemy remains near the Lance";
                if (actions.Execute(candidate))
                {
                    ctx.Trace.Info(
                        "Forgelance",
                        $"lance payoff spell=#{spellId} lanceCell={lance.Cell.Id} enemies={nearbyEnemies.Length}");
                    return true;
                }
            }

            return false;
        }

        private static bool TryUsefulRecall(
            AdventurerContext ctx,
            AdventurerActions actions,
            SummonedMonster lance)
        {
            // Distance alone is not enough: a Lance can be close to an enemy
            // while its oriented damage zone still has no legal target. Keep
            // that state actionable by recalling it and letting the next plan
            // establish a new placement with a concrete payoff.
            var hasLivingEnemy = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null);
            var lanceStranded = hasLivingEnemy && !HasLegalLancePayoff(ctx, actions, lance);

            if (IsUnderPressure(ctx)
                && ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.65d
                && AdventurerMechanicExecution.TryExecuteSelf(
                    actions,
                    ctx,
                    Chevalerie,
                    "advisor: forgelance pressured heal and recall"))
            {
                return true;
            }

            // Muspel removes every planted Lance Incendiaire while it recalls
            // the Lance, so the owned Lance count is a payoff on its own. A
            // stranded board with no enemy in the recall zone is exactly where
            // the cleanup matters; requiring a nearby enemy kept the cast at
            // zero.
            var plantedLances = CountPlantedLances(ctx);
            if (ShouldTryMuspelRecall(
                    ctx.DominantElement,
                    plantedLances,
                    EnemyWithin(ctx, ctx.Fighter.Position.Point, 2))
                && AdventurerMechanicExecution.TryExecuteSelf(
                    actions,
                    ctx,
                    Muspel,
                    $"advisor: forgelance Muspel recall with {plantedLances} planted lance(s)",
                    isDamage: true))
            {
                return true;
            }

            if (ctx.DominantElement == AdventurerElement.Water
                && EnemyWithin(ctx, ctx.Fighter.Position.Point, 2)
                && TryExecuteJormunAgainstEnemy(
                    ctx,
                    actions,
                    null,
                    "advisor: forgelance Jormun enemy payoff with enemies in caster/lance zone"))
            {
                return true;
            }

            if (!lanceStranded)
                return false;

            var epiloguePlan = actions.FindCastPlanOnCell(Epilogue, lance.Cell);
            if (epiloguePlan != null && epiloguePlan.MovementCost == 0)
            {
                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    epiloguePlan,
                    null,
                    "advisor: forgelance recall stranded lance with Epilogue");
                candidate.IsSetup = true;
                candidate.RequiresImmediateReplan = true;
                candidate.MechanicPriority = AdventurerCandidatePriority.Positioning;
                candidate.ExpectedPayoff = 24d;
                candidate.PlannedApReward = 1;
                candidate.AbandonCondition = "keep Lance deployed if an enemy is still close enough for a remote payoff";
                if (actions.Execute(candidate))
                    return true;
            }

            var renommeePlan = actions.FindCastPlan(Renommee, lance);
            if (renommeePlan != null && renommeePlan.MovementCost == 0)
            {
                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    renommeePlan,
                    lance,
                    "advisor: forgelance recall stranded lance with Renommee");
                candidate.MechanicPriority = AdventurerCandidatePriority.Positioning;
                candidate.ExpectedPayoff = 32d;
                candidate.MechanicPayoffScore = candidate.ExpectedPayoff;
                candidate.MechanicPayoffReason = "recall stranded Lance and reopen the Water lance cycle";
                candidate.MechanicPayoffEvaluated = true;
                candidate.RequiresImmediateReplan = true;
                candidate.AbandonCondition = "keep Lance deployed if an enemy is still close enough for a remote payoff";
                if (actions.Execute(candidate))
                    return true;
            }

            return false;
        }

        private static bool HasLegalLancePayoff(
            AdventurerContext ctx,
            AdventurerActions actions,
            SummonedMonster lance)
        {
            if (ctx?.Fighter == null || actions == null || lance?.Cell == null)
                return false;

            foreach (var spellId in GetLancePayoffs(ctx.DominantElement).Where(actions.IsSpellKnown))
            {
                if (spellId == Jormun)
                {
                    if ((ctx.Enemies ?? Enumerable.Empty<FightActor>())
                        .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                        .Any(enemy =>
                        {
                            var plan = actions.FindCastPlan(Jormun, enemy);
                            return plan != null && plan.MovementCost == 0;
                        }))
                    {
                        return true;
                    }

                    continue;
                }

                if (actions.GetDamageZoneEnemies(spellId, lance.Cell).Count == 0)
                    continue;

                var planOnLance = actions.FindCastPlanOnCell(spellId, lance.Cell);
                if (planOnLance != null && planOnLance.MovementCost == 0)
                    return true;
            }

            return false;
        }

        private static bool TryExecuteJormunAgainstEnemy(
            AdventurerContext ctx,
            AdventurerActions actions,
            SummonedMonster lance,
            string reason)
        {
            foreach (var enemy in (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => enemy.LifePoints)
                .ThenBy(enemy => enemy.Id))
            {
                // Jormun's live contract has TargetMask A: the enemy is the
                // cast target.  The Lance is only consumed/moved by the
                // spell's F7139 effect package and must never be substituted
                // for that target (nor may the caster be passed as target).
                var plan = actions.FindCastPlan(Jormun, enemy);
                if (plan == null || plan.MovementCost != 0)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    enemy,
                    reason,
                    isDamage: true);
                candidate.MechanicPriority = AdventurerCandidatePriority.StrongImmediate;
                candidate.ExpectedPayoff = 45d;
                candidate.MechanicPayoffScore = candidate.ExpectedPayoff;
                candidate.MechanicPayoffReason = "legal enemy target on the Jormun Lance line";
                candidate.MechanicPayoffEvaluated = true;
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "forgelance Jormun enemy target and Lance movement verified");
                candidate.AbandonCondition = "abandon Jormun if the enemy leaves the legal line or the Lance is gone";
                if (!actions.Execute(candidate))
                    continue;

                ctx.Trace.Info(
                    "Forgelance",
                    lance == null
                        ? $"Jormun enemy payoff target={enemy.Id}"
                        : $"lance payoff spell=#{Jormun} target={enemy.Id} lanceCell={lance.Cell.Id}");
                return true;
            }

            return false;
        }

        private static IEnumerable<Cell> FindLancePlacementCells(
            AdventurerContext ctx,
            FightActor target,
            int payoffRadius)
        {
            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && new MapPoint(cell).ManhattanDistanceTo(target.Position.Point) <= payoffRadius)
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .ToArray();
        }

        private static int FindConcreteLanceSetupFollowUp(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            Cell lanceCell,
            int setupSpellId)
        {
            var setupCost = GetApCost(ctx, setupSpellId);
            var remainingAp = Math.Max(0, ctx.Fighter.AP - setupCost);
            var lancePoint = new MapPoint(lanceCell);

            foreach (var spellId in GetSetupPayoffs(ctx.DominantElement))
            {
                var cost = GetApCost(ctx, spellId);
                if (!actions.IsSpellKnown(spellId) || cost <= 0 || cost > remainingAp)
                    continue;

                if (IsMeaningfulAfterLancePlacement(ctx, target, lancePoint, spellId))
                    return spellId;
            }

            return 0;
        }

        private static bool IsMeaningfulAfterLancePlacement(
            AdventurerContext ctx,
            FightActor target,
            MapPoint lancePoint,
            int spellId)
        {
            if (ctx?.Fighter == null || target?.Cell == null)
                return false;

            var targetPoint = target.Position.Point;
            var distance = lancePoint.ManhattanDistanceTo(targetPoint);

            switch (spellId)
            {
                case 23755: // Moulin Rouge: diagonal cross 3 around the Lance.
                case 23756: // Fer Rouge: fire square 2 around the Lance.
                    return IsFireLanceFollowUpMeaningful(
                        spellId,
                        lancePoint.IsOnSameDiagonal(targetPoint),
                        (int)distance);
                case 23738: // Terre du Milieu: compact zone around the Lance.
                    return distance <= 1;
                case 23736: // Effondrement: radius 2 around the Lance.
                case 23742: // Moulin à Vent: radius 2 around the Lance.
                case 24219: // Pluie d'Airain: radius 2 around the Lance.
                case 23743: // Dégagement: Lance-centered zone, then recall.
                    return distance <= 2;
                case Jormun:
                {
                    var origin = ctx.Fighter.Position.Point;
                    if (!origin.IsOnSameLine(lancePoint))
                        return false;
                    return origin.GetCellsInLine(lancePoint).Any(point => point.CellId == targetPoint.CellId);
                }
                default:
                    return false;
            }
        }

        internal static bool IsFireLanceFollowUpMeaningful(
            int spellId,
            bool sameDiagonal,
            int distance)
        {
            switch (spellId)
            {
                case 23755: // Moulin Rouge: diagonal cross 3 around the Lance.
                    return sameDiagonal && distance / 2 <= 3;
                case 23756: // Fer Rouge: fire square 2 around the Lance.
                    return distance <= 2;
                default:
                    return false;
            }
        }

        internal static bool ShouldTryMuspelRecall(
            AdventurerElement element,
            int plantedLances,
            bool enemyWithinRecallZone)
        {
            return element == AdventurerElement.Fire
                && (plantedLances > 0 || enemyWithinRecallZone);
        }

        private static IEnumerable<int> GetSetupPayoffs(AdventurerElement element)
        {
            if (element == AdventurerElement.Water)
                return new[] { Jormun };
            return GetLancePayoffs(element);
        }

        private static int GetApCost(AdventurerContext ctx, int spellId)
        {
            var spell = ctx?.Fighter?.GetSpell(spellId);
            return spell?.CurrentSpellLevel != null
                ? (int)spell.CurrentSpellLevel.ApCost
                : int.MaxValue;
        }

        internal static IEnumerable<int> GetLancePayoffs(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return FireLancePayoffs;
                case AdventurerElement.Water:
                    // Jormun is the Water Lance payoff: it is cast on the
                    // owned Lance line, damages through the Lance and applies
                    // the Water movement/recall package. Keeping it in the
                    // same centered-payoff path as the other elements makes
                    // the setup -> payoff dependency observable on the live
                    // board instead of treating Water as setup-only.
                    return new[] { Jormun };
                case AdventurerElement.Earth:
                    return EarthLancePayoffs;
                case AdventurerElement.Air:
                    return AirLancePayoffs;
                default:
                    return Enumerable.Empty<int>();
            }
        }

        internal static IEnumerable<int> GetDirectLanceEstablishers(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return new[] { LanceAIncendie, Maelstrom };
                case AdventurerElement.Air:
                    return new[] { JavelineDeMyr, LanceCyclone };
                case AdventurerElement.Water:
                    return new[] { LanceDuLac, JavelotFoudre };
                case AdventurerElement.Earth:
                    return new[] { EpieuSismique };
                default:
                    return Enumerable.Empty<int>();
            }
        }

        // Epilogue and Oriflamme both summon the Lance (effect 181 -> 7139)
        // from the armed state, so they establish it for every element.
        internal static IEnumerable<int> GetGeneralLanceEstablishers()
        {
            return new[] { Epilogue, Oriflamme };
        }

        /// <summary>
        /// True only for payoffs whose 2.73 contract resolves the damage
        /// around the owned Lance while the caster is Disarmed (target masks
        /// carrying *E3361 / *E3589). Only those can be asserted to land on
        /// the observed Lance cell; the base-profile loop spells damage around
        /// the caster or the targeted cell instead.
        /// </summary>
        internal static bool IsRemoteLanceCenteredPayoff(AdventurerElement element, int spellId)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return spellId == 23756 || spellId == 23755;
                case AdventurerElement.Earth:
                    return spellId == 23738 || spellId == 23736;
                case AdventurerElement.Water:
                    // Jormun is the Water exception: its contract targets an
                    // enemy and the Lance line is resolved by the effect
                    // package, so its cast is legitimately not centered on
                    // the Lance cell.
                    return false;
                case AdventurerElement.Air:
                    return spellId == 23742 || spellId == 24219 || spellId == 23743;
                default:
                    return false;
            }
        }

        private static bool EnemyWithin(AdventurerContext ctx, MapPoint center, int radius)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && center.ManhattanDistanceTo(enemy.Position.Point) <= radius);
        }

        private static bool IsUnderPressure(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;

            var lowLife = ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.60d;
            var closeEnemy = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 3);
            return lowLife || closeEnemy;
        }
    }
}

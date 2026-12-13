using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Adds Ouginak-only intentions to the shared planner. It never owns turn
    /// execution: damage, summons and the final movement choice stay common.
    /// </summary>
    public sealed class OuginakAdventurerController
    {
        private const int PreyState = 516;
        private const int Prey = 13748;
        private const int Gibier = 13786;
        private const int Apaisement = 13769;
        private const int Arcanin = 13771;
        // Flair (13749) is the base profile of the marked-prey tool. The
        // alternate profile exposes the equivalent spell as 13805.
        private const int Acharnement = 13749;
        private const int AlternateAcharnement = 13805;
        private const int RageState = 514;
        private const int RageIncrementSpell = 23977;
        private const double PreyLockPayoff = 10d;
        internal const double SurvivalLifeRatio = 0.35d;

        private static readonly int[] s_preySpellPreference = { Prey, Gibier };

        public void CollectIntents(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null || !actions.IsCollectingIntents)
                return;

            var target = SelectActivePrey(ctx, actions) ?? actions.SelectBestEnemy();
            if (target == null)
                return;

            ctx.Trace.Info(
                "Ouginak",
                $"controller=prey-intent-only element={ctx.DominantElement}");

            if (LifeRatio(ctx.Fighter) < SurvivalLifeRatio
                && !actions.HasBuffFromSpell(ctx.Fighter, Apaisement)
                && actions.TryCastSelfBuff(Apaisement, "ouginak survival below 35 percent"))
            {
                return;
            }

            if (actions.HasState(target, PreyState))
            {
                if (TryProposeAcharnementOnPrey(ctx, actions, target))
                    return;

                if (TryProposeRageBuilder(ctx, actions, target))
                    return;

                TryProposeRageConversion(ctx, actions);
                return;
            }

            if (TryProposeReachablePreyMark(ctx, actions, target))
            {
                TryProposeRageConversion(ctx, actions);
                return;
            }

            if (TryProposeRageConversion(ctx, actions))
                return;

            TryProposeSafeNextTurnPreyApproach(ctx, actions, target);
        }

        internal static int SelectPreySpell(IEnumerable<int> legalSpellIds)
        {
            var legal = new HashSet<int>(legalSpellIds ?? Enumerable.Empty<int>());
            return s_preySpellPreference.FirstOrDefault(legal.Contains);
        }

        internal static int SelectAcharnementSpell(IEnumerable<int> knownSpellIds)
        {
            var known = new HashSet<int>(knownSpellIds ?? Enumerable.Empty<int>());
            return known.Contains(Acharnement)
                ? Acharnement
                : known.Contains(AlternateAcharnement)
                    ? AlternateAcharnement
                    : 0;
        }

        internal static bool IsRageGeneratingEffect(int effectId, int payloadSpellId)
        {
            return payloadSpellId == RageIncrementSpell
                && (effectId == (int)EffectsEnum.Effect_CastSpell_1160
                    || effectId == (int)EffectsEnum.Effect_CastSpell_1017
                    || effectId == (int)EffectsEnum.Effect_CastSpell_1175
                    || effectId == (int)EffectsEnum.Effect_TriggerBuff
                    || effectId == (int)EffectsEnum.Effect_TriggerBuff_793
                    || effectId == (int)EffectsEnum.Effect_2792
                    || effectId == (int)EffectsEnum.Effect_2794);
        }

        internal static bool IsRageGeneratingSpell(AdventurerSpellFacts facts)
        {
            return facts?.Spell?.CurrentSpellLevel?.Effects?.Any(effect => effect != null
                && IsRageGeneratingEffect((int)effect.EffectId, effect.DiceNum)) == true;
        }

        internal static double CalculatePreyPayoff(
            int healingPercent,
            int missingLife,
            int bestDominantDamage)
        {
            return CalculatePreyPayoff(
                healingPercent,
                missingLife,
                bestDominantDamage,
                1);
        }

        internal static double CalculatePreyPayoff(
            int healingPercent,
            int missingLife,
            int bestDominantDamage,
            int expectedHitCount)
        {
            var healPerHit = Math.Floor(
                Math.Max(0, bestDominantDamage) * Math.Max(0, healingPercent) / 100d);
            var heal = Math.Min(
                Math.Max(0, missingLife),
                healPerHit * Math.Max(1, expectedHitCount));
            return PreyLockPayoff + heal;
        }

        internal static bool ShouldProposePreyApproach(
            bool provesProgress,
            bool safe,
            bool opensNextTurn,
            double payoff)
        {
            return provesProgress && safe && opensNextTurn && payoff > 0d;
        }

        private static bool TryProposeRageBuilder(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null
                || actions == null
                || target == null
                || !target.IsAlive()
                || ctx.Fighter.HasState(RageState)
                || SelectAcharnementSpell(
                    actions.GetKnownSpellFacts()
                        .Where(entry => entry != null)
                        .Select(entry => entry.SpellId)) <= 0)
            {
                return false;
            }

            var dominant = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var builderChoice = actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null
                    && IsRageGeneratingSpell(facts)
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    && facts.Semantic.ApCost <= ctx.Fighter.AP)
                .Select(facts => new
                {
                    Facts = facts,
                    Plan = actions.FindCastPlan(facts.SpellId, target),
                    OffDominant = AdventurerActions.IsOffDominantElementDamage(
                        ctx.DominantElement,
                        dominant,
                        facts.SpellId,
                        facts.Semantic),
                    Damage = Math.Max(
                        0,
                        AdventurerDamageEstimator.Estimate(
                            facts.Semantic,
                            ctx.Fighter,
                            target))
                })
                .Where(entryChoice => entryChoice.Plan != null)
                .OrderBy(entryChoice => entryChoice.OffDominant ? 1 : 0)
                .ThenBy(entryChoice => entryChoice.Plan.MovementCost)
                .ThenByDescending(entryChoice => entryChoice.Damage)
                .ThenBy(entryChoice => entryChoice.Facts.Semantic.ApCost)
                .FirstOrDefault();

            if (builderChoice == null)
                return false;

            var payoff = Math.Max(120d, CalculateAcharnementPayoff(builderChoice.Damage));
            ctx.Trace.Info(
                "Ouginak",
                $"rage-builder spell={builderChoice.Facts.SpellId} target={target.Id} "
                + $"offDominant={builderChoice.OffDominant} move={builderChoice.Plan.MovementCost}");
            return actions.Execute(new AdventurerCandidate
            {
                SpellId = builderChoice.Facts.SpellId,
                Target = target,
                CastCell = builderChoice.Plan.CastCell,
                MoveCell = builderChoice.Plan.MoveCell,
                MovementCost = builderChoice.Plan.MovementCost,
                ApCost = builderChoice.Facts.Semantic.ApCost,
                IsDamage = true,
                AllowOffDominantElement = builderChoice.OffDominant,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = payoff,
                MechanicPayoffReason = "ouginak builds Rage for the marked-prey tool",
                MechanicPriority = AdventurerCandidatePriority.StrongImmediate,
                ExpectedPayoff = payoff,
                IntentPurpose = "build Rage before Flair or Acharnement on the marked prey",
                AbandonCondition = "the prey dies, loses the mark, or Rage becomes available",
                Reason = "ouginak Rage builder before the marked-prey tool"
            });
        }

        /// <summary>
        /// Arcanin is the Rage conversion: it spends the 514 stack for a
        /// three-turn Puissance boost that the shared turn simulator already
        /// applies to every following dominant hit. The controller proposes it
        /// before the strike, next to the prey mark instead of replacing it.
        /// </summary>
        private static bool TryProposeRageConversion(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null
                || actions == null
                || !actions.IsSpellKnown(Arcanin)
                || !ctx.Fighter.HasState(RageState)
                || actions.HasBuffFromSpell(ctx.Fighter, Arcanin))
            {
                return false;
            }

            var facts = FindSpellFacts(actions, Arcanin);
            if (facts?.Semantic == null || facts.Semantic.ApCost > ctx.Fighter.AP)
                return false;

            var payoff = CalculateRageConversionPayoff(
                ReadDamageBuffValue(facts),
                CountDominantStrikes(ctx, actions, ctx.Fighter.AP - facts.Semantic.ApCost));
            if (payoff <= 0d)
                return false;

            return actions.TryCastSelfBuff(
                Arcanin,
                "ouginak Arcanin converts Rage into Puissance before the dominant strike",
                payoff);
        }

        /// <summary>
        /// Acharnement is the marked-prey follow-up: the 115% vulnerability
        /// only pays off while the prey still carries state 516 and the
        /// Ouginak can amplify its own following strikes from where it stands.
        /// </summary>
        private static bool TryProposeAcharnementOnPrey(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null
                || actions == null
                || target == null
                || !actions.HasState(target, PreyState)
                )
            {
                return false;
            }

            var acharnement = SelectAcharnementSpell(
                actions.GetKnownSpellFacts()
                    .Where(entry => entry != null)
                    .Select(entry => entry.SpellId));
            if (acharnement <= 0 || actions.HasBuffFromSpell(target, acharnement))
                return false;

            var facts = FindSpellFacts(actions, acharnement);
            if (facts?.Semantic == null || facts.Semantic.ApCost > ctx.Fighter.AP)
                return false;

            var plan = actions.FindCastPlan(acharnement, target);
            ctx.Trace.Info(
                "Ouginak",
                $"prey-tool spell={acharnement} target={target.Id} "
                + $"prey={actions.HasState(target, PreyState)} rage={ctx.Fighter.HasState(RageState)} "
                + $"plan={(plan != null ? "yes" : "no")} move={plan?.MovementCost ?? -1}");
            if (plan == null || plan.MovementCost != 0)
                return false;

            var payoff = CalculateAcharnementPayoff(
                GetBestDominantDamage(ctx, actions, target));
            return actions.Execute(new AdventurerCandidate
            {
                SpellId = acharnement,
                Target = target,
                CastCell = plan.CastCell,
                MovementCost = 0,
                ApCost = facts.Semantic.ApCost,
                IsDebuff = true,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = payoff,
                MechanicPayoffReason = "ouginak Acharnement amplifies the marked prey",
                MechanicPriority = AdventurerCandidatePriority.StrongImmediate,
                ExpectedPayoff = payoff,
                IntentPurpose = "amplify the prey before the follow-up strikes",
                AbandonCondition = "prey dies, loses the mark, or the buff is already active",
                Reason = "ouginak Acharnement on the prey"
            });
        }

        internal static double CalculateAcharnementPayoff(int bestDominantDamage)
        {
            if (bestDominantDamage <= 0)
                return 80d;

            return Math.Max(80d, Math.Min(400d, bestDominantDamage * 0.3d));
        }

        internal static double CalculateRageConversionPayoff(int flatPuissance, int boostedHits)
        {
            if (flatPuissance <= 0)
                return 0d;

            return flatPuissance * (Math.Min(3, Math.Max(1, boostedHits)) + 1);
        }

        private static int ReadDamageBuffValue(AdventurerSpellFacts facts)
        {
            var buffs = facts?.Semantic?.Buffs;
            if (buffs == null)
                return 0;

            return buffs
                .Where(buff => buff != null
                    && buff.Type == BuffType.Damage
                    && !buff.IsPercent)
                .Select(buff => Math.Max(0, buff.Value))
                .DefaultIfEmpty(0)
                .Max();
        }

        private static int CountDominantStrikes(
            AdventurerContext ctx,
            AdventurerActions actions,
            int remainingAp)
        {
            var dominant = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var strikes = 0;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || !dominant.Contains(facts.SpellId)
                    || facts.Semantic.ApCost > remainingAp
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                if ((ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Any(enemy => enemy != null
                        && enemy.IsAlive()
                        && actions.FindCastPlan(facts.SpellId, enemy) != null))
                {
                    strikes++;
                }
            }

            return strikes;
        }

        private static bool TryProposeReachablePreyMark(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var legalPlans = s_preySpellPreference
                .Select(markId => actions.FindCastPlan(markId, target))
                .Where(castPlan => castPlan != null)
                .ToList();
            var selectedSpellId = SelectPreySpell(legalPlans.Select(castPlan => castPlan.SpellId));
            if (selectedSpellId <= 0)
                return false;

            var selectedPlan = legalPlans.First(entry => entry.SpellId == selectedSpellId);
            var facts = FindSpellFacts(actions, selectedSpellId);
            var payoff = CalculateLivePreyPayoff(ctx, actions, target, facts);
            return actions.Execute(new AdventurerCandidate
            {
                SpellId = selectedSpellId,
                Target = target,
                CastCell = selectedPlan.CastCell,
                MoveCell = selectedPlan.MoveCell,
                MovementCost = selectedPlan.MovementCost,
                ApCost = facts?.Semantic != null ? facts.Semantic.ApCost : 0,
                IsSetup = true,
                AllowLowPayoffMove = true,
                FollowUpScore = payoff,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = payoff,
                MechanicPayoffReason = "prey focus, healing and unlocked damage",
                ExpectedPayoff = payoff,
                IntentPurpose = "mark the focus target before sustained pressure",
                ReservedAp = facts?.Semantic != null ? facts.Semantic.ApCost : 0,
                AbandonCondition = "target dies, is already prey, or mark is no longer legal",
                Reason = selectedSpellId == Prey
                    ? "ouginak Proie before sustained pressure"
                    : "ouginak Gibier because Proie is unavailable"
            });
        }

        private static bool TryProposeSafeNextTurnPreyApproach(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var movementPolicy = Policies.AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Ouginak)?.MovementPolicy;
            if (movementPolicy == null || !ctx.Fighter.CanMove())
                return false;

            foreach (var spellId in s_preySpellPreference)
            {
                var facts = FindSpellFacts(actions, spellId);
                if (facts?.Semantic == null || actions.FindCastPlan(spellId, target) != null)
                    continue;

                var futurePlan = actions.FindCastPlanWithAdditionalMovement(
                    spellId,
                    target,
                    ctx.Fighter.MP);
                if (futurePlan == null)
                    continue;

                if (!movementPolicy.TryFindTargetProgressCell(
                        ctx,
                        actions,
                        target,
                        facts,
                        out var moveCell,
                        out var moveReason))
                {
                    continue;
                }

                var safe = AdventurerMovementPolicy.IsCellSafeFromEnemyAttackNextTurn(ctx, moveCell);
                var opensNextTurn = CanReachPreyOpeningNextTurn(
                    ctx,
                    actions,
                    spellId,
                    target,
                    moveCell,
                    futurePlan);
                var payoff = CalculateLivePreyPayoff(ctx, actions, target, facts);
                if (!ShouldProposePreyApproach(true, safe, opensNextTurn, payoff))
                    continue;

                var proposalCount = actions.ProposedCandidates.Count;
                if (!actions.TryMoveToCell(
                        moveCell,
                        moveReason ?? "ouginak prey next-turn approach",
                        allowTackleRiskWithRemainingAp: false,
                        traceFailedMove: false))
                {
                    continue;
                }

                actions.FlushPendingIntentMovement();
                var movement = actions.ProposedCandidates
                    .Skip(proposalCount)
                    .FirstOrDefault(candidate => candidate != null
                        && candidate.IsMovement
                        && candidate.MoveCell?.Id == moveCell.Id);
                if (movement == null)
                    return false;

                movement.Target = target;
                movement.TargetId = target.Id;
                movement.ExpectedPayoff = payoff;
                movement.MechanicPayoffEvaluated = true;
                movement.MechanicPayoffScore = payoff;
                movement.MechanicPayoffReason = "safe progress opens a prey mark next turn";
                movement.MechanicPriority = payoff >= 45d
                    ? AdventurerCandidatePriority.StrongImmediate
                    : AdventurerCandidatePriority.Positioning;
                movement.IntentPurpose = spellId == Prey
                    ? "safe progress toward Proie next turn"
                    : "safe progress toward Gibier because Proie is unavailable";
                movement.ReservedAp = facts.Semantic.ApCost;
                movement.ReservedMp = ctx.Fighter.MP;
                movement.ExpectedTargetCellId = target.Cell.Id;
                movement.ForbiddenTargetStateId = PreyState;
                movement.AbandonCondition = "target moves, dies, becomes prey, or next-turn mark route closes";
                movement.Reason = "ouginak safe next-turn prey approach";
                return true;
            }

            return false;
        }

        private static bool CanReachPreyOpeningNextTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId,
            FightActor target,
            Cell progressCell,
            AdventurerCastPlan futurePlan)
        {
            if (ctx?.Fighter?.Fight == null
                || progressCell == null
                || target?.Cell == null
                || futurePlan == null)
            {
                return false;
            }

            if (actions.CanCastOnCellFromCell(spellId, progressCell, target.Cell))
                return true;

            var openingCell = futurePlan.MoveCell;
            if (openingCell == null)
                return false;
            if (openingCell.Id == progressCell.Id)
                return true;

            var pathfinder = new Pathfinder(
                new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var path = pathfinder.FindPath(
                progressCell.Id,
                openingCell.Id,
                false,
                ctx.Fighter.MP);
            return path != null
                && !path.IsEmpty()
                && path.EndCell?.Id == openingCell.Id
                && path.MPCost <= ctx.Fighter.MP;
        }

        private static double CalculateLivePreyPayoff(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            AdventurerSpellFacts markFacts)
        {
            var bestDominantDamage = GetBestDominantDamage(ctx, actions, target);
            var missingLife = ctx.Fighter != null
                ? Math.Max(0, ctx.Fighter.MaxLifePoints - ctx.Fighter.LifePoints)
                : 0;
            var expectedHitCount = bestDominantDamage > 0 && target?.LifePoints > 0
                ? Math.Min(8, Math.Max(1, (int)Math.Ceiling(target.LifePoints / (double)bestDominantDamage)))
                : 1;
            return CalculatePreyPayoff(
                ReadHealingPercent(markFacts),
                missingLife,
                bestDominantDamage,
                expectedHitCount);
        }

        private static int GetBestDominantDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var bestDominantDamage = 0;
            var dominant = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(entry => entry?.Semantic != null && dominant.Contains(entry.SpellId)))
            {
                if (!AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                    continue;

                var damage = Math.Max(
                    0,
                    AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, target));
                bestDominantDamage = Math.Max(bestDominantDamage, damage);
            }

            return bestDominantDamage;
        }

        private static int ReadHealingPercent(AdventurerSpellFacts facts)
        {
            var effects = facts?.Spell?.CurrentSpellLevel?.Effects;
            if (effects == null)
                return 0;

            return effects
                .Where(effect => effect != null
                    && (EffectsEnum)effect.EffectId == EffectsEnum.Effect_GiveHpPercentWhenAttack)
                .Select(effect => Math.Max(effect.DiceNum, effect.DiceFace))
                .DefaultIfEmpty(0)
                .Max();
        }

        private static AdventurerSpellFacts FindSpellFacts(AdventurerActions actions, int spellId)
        {
            return actions.GetKnownSpellFacts()
                .FirstOrDefault(entry => entry != null && entry.SpellId == spellId);
        }

        private static FightActor SelectActivePrey(AdventurerContext ctx, AdventurerActions actions)
        {
            return (ctx.Enemies ?? new List<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && actions.HasState(enemy, PreyState))
                .OrderBy(enemy => enemy.Id)
                .FirstOrDefault();
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }
    }
}

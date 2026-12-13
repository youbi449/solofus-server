using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class HuppermageRuneAdvisor : IBreedMechanicAdvisor
    {
        private static readonly AdventurerElement[] s_elements =
        {
            AdventurerElement.Fire,
            AdventurerElement.Water,
            AdventurerElement.Earth,
            AdventurerElement.Air
        };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Huppermage;

        internal static bool ShouldUseDrain(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null
                || candidate?.Target == null
                || candidate.EstimatedDamage <= 0)
            {
                return false;
            }

            var actions = new AdventurerActions(ctx);
            var runeCount = HuppermageRuneProfile.Profile.Read(actions, candidate.Target).Count;
            if (runeCount == 0)
                return false;

            var lethal = candidate.Target.LifePoints > 0
                && candidate.EstimatedDamage >= candidate.Target.LifePoints;
            var decision = HuppermageRuneProfile.Decide(
                BuildCombinationOpportunities(ctx, actions),
                candidate.EstimatedDamage,
                lethal,
                runeCount);
            return decision.UseDrain;
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            var opportunities = BuildCombinationOpportunities(ctx, actions).ToList();
            var drain = FindBestDrainCandidate(ctx, actions);
            var runeCount = drain?.Target != null
                ? HuppermageRuneProfile.Profile.Read(actions, drain.Target).Count
                : 0;
            var drainIsLethal = drain?.Target != null
                && drain.Target.LifePoints > 0
                && drain.EstimatedDamage >= drain.Target.LifePoints;
            var decision = HuppermageRuneProfile.Decide(
                opportunities,
                drainValue: drain?.EstimatedDamage ?? 0d,
                drainIsLethal: drainIsLethal,
                drainRuneCount: runeCount);

            if (drain != null && decision.UseDrain && actions.Execute(drain))
                return true;

            var bestCurrent = decision.BestCurrentTurnCombination;
            if (bestCurrent != null)
            {
                var effect = HuppermageRuneProfile.GetCombinationEffect(
                    bestCurrent.ExistingRune,
                    bestCurrent.Complement);
                var reason = effect != null
                    ? $"advisor: complete best rune combination effect#{effect.EffectSpellId}"
                    : "advisor: complete best rune combination";
                return TrySetupRune(
                    actions,
                    bestCurrent.Target,
                    new[] { bestCurrent.SpellId },
                    reason,
                    allowOffDominantElement: true);
            }

            return false;
        }

        private static AdventurerCandidate FindBestDrainCandidate(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (!actions.GetKnownSpellFacts().Any(
                facts => facts?.SpellId == HuppermageRuneProfile.DrainElemental))
            {
                return null;
            }

            return AdventurerActions.GetPreferredEnemyTargets(ctx)
                .Where(target => HuppermageRuneProfile.Profile.Read(actions, target).Count > 0)
                .Select(target =>
                {
                    var plan = actions.FindCastPlan(HuppermageRuneProfile.DrainElemental, target);
                    if (plan == null)
                        return null;

                    var candidate = AdventurerMechanicExecution.ToCandidate(
                        actions,
                        plan,
                        target,
                        "advisor: drain elemental with active runes",
                        isDamage: true);
                    var runeCount = HuppermageRuneProfile.Profile.Read(actions, target).Count;
                    var strategic = HuppermageRuneProfile.EstimateDrainStrategicValue(
                        candidate.EstimatedDamage,
                        runeCount);
                    candidate.FollowUpScore = strategic;
                    candidate.MechanicPayoffScore = strategic;
                    candidate.MechanicPayoffEvaluated = true;
                    candidate.AllowLowPayoffMove = true;
                    candidate.Priority = runeCount >= 2
                        ? AdventurerCandidatePriority.Emergency
                        : AdventurerCandidatePriority.StrategicSetup;
                    return candidate;
                })
                .Where(candidate => candidate != null && candidate.EstimatedDamage > 0)
                .OrderByDescending(candidate => candidate.Target != null
                    && candidate.Target.LifePoints > 0
                    && candidate.EstimatedDamage >= candidate.Target.LifePoints)
                .ThenByDescending(candidate => candidate.FollowUpScore)
                .ThenByDescending(candidate => candidate.EstimatedDamage)
                .FirstOrDefault();
        }

        private static bool TrySetupRune(
            AdventurerActions actions,
            FightActor target,
            System.Collections.Generic.IEnumerable<int> spellIds,
            string reason,
            bool allowOffDominantElement = false)
        {
            foreach (var spellId in spellIds)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                if (AdventurerMechanicExecution.TryExecuteSpell(
                    actions,
                    spellId,
                    target,
                    reason,
                    isDamage: true,
                    allowOffDominantElement: allowOffDominantElement))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<HuppermageRuneProfile.CombinationOpportunity> BuildCombinationOpportunities(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var learnedSpells = actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null)
                .ToList();
            var targets = AdventurerActions.GetPreferredEnemyTargets(ctx).ToList();

            foreach (var target in targets)
            {
                var runes = HuppermageRuneProfile.Profile.Read(actions, target);
                if (runes.Count == 0)
                    continue;

                foreach (var existingRune in s_elements.Where(runes.Has))
                {
                    foreach (var complement in s_elements.Where(element => !runes.Has(element)))
                    {
                        var setupSpellIds = HuppermageRuneProfile.GetCombinationSetupSpells(complement);
                        foreach (var facts in learnedSpells.Where(entry => setupSpellIds.Contains(entry.SpellId)))
                        {
                            AdventurerCastPlan plan;
                            var timing = GetCombinationTiming(ctx, actions, facts, target, out plan);
                            if (timing == HuppermageRuneProfile.CombinationTiming.None)
                                continue;

                            var setupDamage = ctx?.Fighter == null
                                || ctx.Fighter.Team == null
                                || target.Team == null
                                ? facts.Semantic.TotalAverageDamage
                                : AdventurerDamageEstimator.Estimate(
                                    facts.Semantic,
                                    ctx.Fighter,
                                    target);
                            yield return new HuppermageRuneProfile.CombinationOpportunity(
                                target,
                                existingRune,
                                complement,
                                facts.SpellId,
                                timing,
                                setupDamage,
                                pairEffectValue: HuppermageRuneProfile.EstimatePairEffectValue(
                                    existingRune,
                                    complement,
                                    target),
                                plan: plan);
                        }
                    }
                }
            }
        }

        private static HuppermageRuneProfile.CombinationTiming GetCombinationTiming(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerSpellFacts facts,
            FightActor target,
            out AdventurerCastPlan plan)
        {
            plan = actions.FindCastPlan(facts.SpellId, target);
            if (plan != null)
                return HuppermageRuneProfile.CombinationTiming.CurrentTurn;

            if (ctx?.Fighter == null || facts?.Semantic == null)
                return HuppermageRuneProfile.CombinationTiming.None;

            if (ctx.Fighter.Team == null || ctx.Fighter.Position == null)
            {
                return facts.Semantic.ApCost <= ctx.Fighter.Stats.AP.TotalMax
                    ? HuppermageRuneProfile.CombinationTiming.NextTurn
                    : HuppermageRuneProfile.CombinationTiming.None;
            }

            if (facts.Spell == null
                || target?.Cell == null
                || ctx.Fighter.Cell == null
                || facts.Semantic.ApCost > ctx.Fighter.Stats.AP.TotalMax)
            {
                return HuppermageRuneProfile.CombinationTiming.None;
            }

            var nextTurnCast = new SpellCastInformations(ctx.Fighter, facts.Spell, target.Cell)
            {
                CastCell = ctx.Fighter.Cell,
                BypassedConditions = new[]
                {
                    SpellCastResult.NOT_ENOUGH_AP,
                    SpellCastResult.HISTORY_ERROR
                }
            };

            return ctx.Fighter.CanCastSpell(nextTurnCast) == SpellCastResult.OK
                ? HuppermageRuneProfile.CombinationTiming.NextTurn
                : HuppermageRuneProfile.CombinationTiming.None;
        }
    }
}

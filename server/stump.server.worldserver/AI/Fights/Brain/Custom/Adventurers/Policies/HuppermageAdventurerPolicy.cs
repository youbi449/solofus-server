using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class HuppermageAdventurerPolicy : AdventurerBreedPolicy
    {
        public HuppermageAdventurerPolicy()
            : base(PlayableBreedEnum.Huppermage, "Huppermage rune lane policy", 1, 1, true, 10d, 12d, 5d)
        {
        }

        public override IEnumerable<FightActor> SelectActorTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            if (spellId == HuppermageRuneProfile.Imprint && ctx?.Fighter != null)
                return new[] { ctx.Fighter };

            return base.SelectActorTargets(ctx, spellId, semantic);
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (candidate?.SpellId == HuppermageRuneProfile.Imprint)
            {
                if (HasCastImprintThisRound(ctx?.Fighter))
                {
                    reason = "huppermage imprint already cast this round";
                    return true;
                }

                var actions = new AdventurerActions(ctx);
                var simpleActionValue = EstimateSimpleActionValue(ctx, actions);
                var decision = HuppermageRuneProfile.DecideImprint(
                    HuppermageRuneProfile.CountElementalStateTargets(ctx?.Enemies),
                    HuppermageRuneProfile.CountNewImprintRuneTargets(ctx?.Fighter, ctx?.Enemies),
                    EstimateImprintPlanValue(ctx, simpleActionValue),
                    simpleActionValue);
                if (!decision.UseImprint)
                {
                    reason = decision.RejectionReason;
                    return true;
                }

                candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, decision.Score);
                return false;
            }

            // Drain hits every rune element present; never treat it as off-element.
            if (candidate?.SpellId == HuppermageRuneProfile.DrainElemental)
                return false;

            if (ctx == null
                || candidate == null
                || !candidate.IsDamage
                || candidate.AllowOffDominantElement)
            {
                return false;
            }

            var dominantSpells = BreedElementPriorityRegistry
                .GetDominantElementSpells(ctx)
                .ToArray();
            if (dominantSpells.Length == 0
                || !DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx,
                    candidate,
                    dominantSpells))
            {
                return false;
            }

            reason = "huppermage off-element damage rejected";
            return true;
        }

        private static bool HasCastImprintThisRound(FightActor fighter)
        {
            if (fighter?.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return false;

            var round = fighter.Fight.TimeLine.RoundNumber;
            return fighter.SpellHistory.GetEntries(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.SpellId == HuppermageRuneProfile.Imprint
                    && entry.CastRound == round)
                .Any();
        }

        private static double EstimateSimpleActionValue(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null)
                return 0d;

            var bestDamage = 0d;
            foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
            {
                foreach (var facts in actions.GetKnownSpellFacts())
                {
                    if (facts?.Semantic == null
                        || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                        || facts.Semantic.ApCost > ctx.Fighter.AP
                        || actions.FindCastPlan(facts.SpellId, enemy) == null)
                    {
                        continue;
                    }

                    bestDamage = Math.Max(
                        bestDamage,
                        AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, enemy));
                }
            }

            return bestDamage;
        }

        private static double EstimateImprintPlanValue(
            AdventurerContext ctx,
            double simpleActionValue)
        {
            if (ctx?.Fighter == null)
                return 0d;

            // Imprint (13697) casts the free air-rune spell 6190 on every
            // enemy already carrying an elemental rune. The payoff is the
            // same-turn damage the fresh rune opens plus the new pair it
            // creates, compared against the best simple hit.
            var actions = new AdventurerActions(ctx);
            var planValue = 0d;
            foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null))
            {
                var runes = HuppermageRuneProfile.Profile.Read(actions, enemy);
                if (runes.Count == 0 || runes.Has(AdventurerElement.Air))
                    continue;

                var runeSetup = HuppermageRuneProfile.GetCombinationSetupSpells(AdventurerElement.Air);
                var runeDamage = runeSetup
                    .Select(spellId => ctx.Fighter.GetSpell(spellId))
                    .Where(spell => spell != null)
                    .Select(spell => AdventurerDamageEstimator.Estimate(
                        SpellSemanticCache.Get(spell),
                        ctx.Fighter,
                        enemy))
                    .DefaultIfEmpty(0)
                    .Max();
                var pairEffect = s_elements
                    .Where(element => element != AdventurerElement.Air && runes.Has(element))
                    .Select(element => HuppermageRuneProfile.EstimatePairEffectValue(
                        AdventurerElement.Air,
                        element,
                        enemy))
                    .DefaultIfEmpty(0d)
                    .Max();

                planValue += runeDamage * 0.5d + pairEffect;
            }

            return planValue <= 0d ? 0d : planValue + simpleActionValue;
        }

        private static readonly AdventurerElement[] s_elements =
        {
            AdventurerElement.Fire,
            AdventurerElement.Water,
            AdventurerElement.Earth,
            AdventurerElement.Air
        };

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)        {
            if (candidate?.SpellId != HuppermageRuneProfile.DrainElemental
                || candidate.Target == null
                || ctx == null)
            {
                return 0d;
            }

            var actions = new AdventurerActions(ctx);
            var runeCount = HuppermageRuneProfile.Profile.Read(actions, candidate.Target).Count;
            if (runeCount <= 0)
                return 0d;

            var strategic = HuppermageRuneProfile.EstimateDrainStrategicValue(
                candidate.EstimatedDamage,
                runeCount);
            candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, strategic);
            candidate.AllowLowPayoffMove = true;
            if (candidate.Priority < AdventurerCandidatePriority.StrategicSetup)
            {
                candidate.Priority = runeCount >= 2
                    ? AdventurerCandidatePriority.Emergency
                    : AdventurerCandidatePriority.StrategicSetup;
            }

            return strategic;
        }
    }
}

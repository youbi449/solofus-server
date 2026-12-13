using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum IopBurstPlanKind
    {
        SimpleTurn,
        PuissanceThenBurst,
        PrecipitationThenBurst,
        ChargedColere
    }

    public sealed class IopBoostEffect
    {
        public int SpellId { get; set; }

        public int ApCost { get; set; }

        public int PowerBonus { get; set; }

        public int Duration { get; set; }

        public int GrantedAp { get; set; }

        public bool IsCastable { get; set; }
    }

    public sealed class IopBurstHit
    {
        public int SpellId { get; set; }

        public int ApCost { get; set; }

        public double DamageWithoutBoost { get; set; }

        public double DamagePer100Power { get; set; }

        public int MaxCastPerTurn { get; set; }

        public int MaxCastPerTarget { get; set; }

        public bool IsCastable { get; set; }

        public bool IsChargedColere { get; set; }

        public bool IsCompatibleWithPrecipitation { get; set; } = true;
    }

    public sealed class IopBurstSnapshot
    {
        public int AvailableAp { get; set; }

        public int TargetLife { get; set; }

        public IopBoostEffect Puissance { get; set; }

        public IopBoostEffect Precipitation { get; set; }

        public IopBurstHit[] Hits { get; set; } = new IopBurstHit[0];
    }

    public sealed class IopBurstPlanEvaluation
    {
        public IopBurstPlanKind Kind { get; set; }

        public int SetupSpellId { get; set; }

        public int SetupApCost { get; set; }

        public int FollowUpSpellId { get; set; }

        public int FollowUpApCost { get; set; }

        public double BestSimpleDamage { get; set; }

        public double SelectedDamage { get; set; }

        public double Advantage { get; set; }

        public string Reason { get; set; }
    }

    public static class IopBurstPlanEvaluator
    {
        public static IopBurstPlanEvaluation Evaluate(IopBurstSnapshot snapshot)
        {
            if (snapshot == null)
                return Simple(0d, 0, "iop burst input missing");

            var simple = BestHit(snapshot.Hits, snapshot.AvailableAp, 0);
            var chargedColere = (snapshot.Hits ?? new IopBurstHit[0])
                .Where(hit => hit != null
                    && hit.IsChargedColere
                    && hit.IsCastable
                    && hit.ApCost > 0
                    && hit.ApCost <= snapshot.AvailableAp)
                .OrderByDescending(hit => hit.DamageWithoutBoost)
                .FirstOrDefault();
            if (snapshot.TargetLife > 0
                && chargedColere != null
                && chargedColere.DamageWithoutBoost >= snapshot.TargetLife)
            {
                return ChargedColere(chargedColere, simple.Damage, "charged colere is lethal");
            }
            if (snapshot.TargetLife > 0 && simple.Damage >= snapshot.TargetLife)
                return Simple(simple.Damage, simple.SpellId, "simple turn is lethal");

            if (chargedColere != null)
                return ChargedColere(chargedColere, simple.Damage, "charged colere is ready");

            IopBurstPlanEvaluation selectedBoost = null;
            var puissance = snapshot.Puissance;
            if (puissance != null
                && puissance.IsCastable
                && puissance.ApCost > 0
                && puissance.Duration > 0
                && puissance.PowerBonus > 0)
            {
                var boosted = BestHit(
                    snapshot.Hits,
                    snapshot.AvailableAp - puissance.ApCost,
                    puissance.PowerBonus);
                if (boosted.Damage > simple.Damage)
                {
                    selectedBoost = new IopBurstPlanEvaluation
                    {
                        Kind = IopBurstPlanKind.PuissanceThenBurst,
                        SetupSpellId = puissance.SpellId,
                        SetupApCost = puissance.ApCost,
                        FollowUpSpellId = boosted.SpellId,
                        FollowUpApCost = boosted.ApCost,
                        BestSimpleDamage = simple.Damage,
                        SelectedDamage = boosted.Damage,
                        Advantage = boosted.Damage - simple.Damage,
                        Reason = "puissance burst beats simple turn"
                    };
                }
            }

            var precipitation = snapshot.Precipitation;
            if (precipitation != null
                && precipitation.IsCastable
                && precipitation.ApCost > 0
                && precipitation.Duration > 0
                && precipitation.GrantedAp > 0)
            {
                var precipitationAp = snapshot.AvailableAp
                    - precipitation.ApCost
                    + precipitation.GrantedAp;
                var burst = BestHit(snapshot.Hits, precipitationAp, 0, true);
                var selectedDamage = selectedBoost?.SelectedDamage ?? simple.Damage;
                if (burst.Damage > selectedDamage)
                {
                    selectedBoost = new IopBurstPlanEvaluation
                    {
                        Kind = IopBurstPlanKind.PrecipitationThenBurst,
                        SetupSpellId = precipitation.SpellId,
                        SetupApCost = precipitation.ApCost,
                        FollowUpSpellId = burst.SpellId,
                        FollowUpApCost = burst.ApCost,
                        BestSimpleDamage = simple.Damage,
                        SelectedDamage = burst.Damage,
                        Advantage = burst.Damage - simple.Damage,
                        Reason = "precipitation burst beats simple turn"
                    };
                }
            }

            if (selectedBoost != null)
                return selectedBoost;

            return Simple(simple.Damage, simple.SpellId, "simple turn is at least as useful");
        }

        private static IopBurstProjection BestHit(
            IopBurstHit[] hits,
            int apBudget,
            int powerBonus,
            bool requiresPrecipitationCompatibility = false)
        {
            if (apBudget <= 0)
                return new IopBurstProjection();

            return (hits ?? new IopBurstHit[0])
                .Where(hit => hit != null
                    && hit.IsCastable
                    && hit.ApCost > 0
                    && hit.ApCost <= apBudget
                    && (!requiresPrecipitationCompatibility
                        || hit.IsCompatibleWithPrecipitation))
                .Select(hit =>
                {
                    var count = MaximumCastCount(hit, apBudget);
                    var perCast = hit.DamageWithoutBoost
                        + hit.DamagePer100Power * powerBonus / 100d;
                    return new IopBurstProjection
                    {
                        SpellId = hit.SpellId,
                        ApCost = hit.ApCost,
                        Damage = Math.Max(0d, perCast) * count
                    };
                })
                .OrderByDescending(plan => plan.Damage)
                .ThenBy(plan => plan.SpellId)
                .FirstOrDefault() ?? new IopBurstProjection();
        }

        private static int MaximumCastCount(IopBurstHit hit, int apBudget)
        {
            var count = apBudget / hit.ApCost;
            if (hit.MaxCastPerTurn > 0)
                count = Math.Min(count, hit.MaxCastPerTurn);
            if (hit.MaxCastPerTarget > 0)
                count = Math.Min(count, hit.MaxCastPerTarget);
            return Math.Max(0, count);
        }

        private static IopBurstPlanEvaluation Simple(
            double damage,
            int spellId,
            string reason)
        {
            return new IopBurstPlanEvaluation
            {
                Kind = IopBurstPlanKind.SimpleTurn,
                FollowUpSpellId = spellId,
                BestSimpleDamage = damage,
                SelectedDamage = damage,
                Reason = reason
            };
        }

        private static IopBurstPlanEvaluation ChargedColere(
            IopBurstHit hit,
            double simpleDamage,
            string reason)
        {
            return new IopBurstPlanEvaluation
            {
                Kind = IopBurstPlanKind.ChargedColere,
                FollowUpSpellId = hit.SpellId,
                FollowUpApCost = hit.ApCost,
                BestSimpleDamage = simpleDamage,
                SelectedDamage = hit.DamageWithoutBoost,
                Advantage = hit.DamageWithoutBoost - simpleDamage,
                Reason = reason
            };
        }

        private sealed class IopBurstProjection
        {
            public int SpellId { get; set; }

            public int ApCost { get; set; }

            public double Damage { get; set; }
        }
    }

    public sealed class IopBurstRuntimeDecision
    {
        public IopBurstPlanEvaluation Evaluation { get; set; }

        public FightActor Target { get; set; }
    }

    /// <summary>
    /// Converts the learned Iop spells and the current board into the small
    /// public burst contract above.  Spell ranks, effects and cast limits come
    /// from the live spell levels; the adapter does not invent a boost value.
    /// </summary>
    public static class IopBurstRuntimeAdapter
    {
        public const int PrecipitationSpellId = 13114;
        public const int PuissanceSpellId = 13118;
        // Base profile of the Colère de Iop pair; 13124 is the alternate
        // variant and is never learned by a companion.
        public const int ColereSpellId = 13156;

        public static IopBurstRuntimeDecision Evaluate(
            AdventurerContext context,
            AdventurerActions actions = null)
        {
            if (context?.Fighter == null)
            {
                return new IopBurstRuntimeDecision
                {
                    Evaluation = IopBurstPlanEvaluator.Evaluate(null)
                };
            }

            actions = actions ?? new AdventurerActions(context);
            var puissance = BuildBoost(
                context,
                actions,
                PuissanceSpellId,
                EffectsEnum.Effect_IncreaseDamage_138);
            var precipitation = BuildBoost(
                context,
                actions,
                PrecipitationSpellId,
                EffectsEnum.Effect_AddAP_111);
            var decisions = new List<IopBurstRuntimeDecision>();

            foreach (var enemy in context.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy?.Cell == null || !enemy.IsAlive())
                    continue;

                var hits = BuildHits(context, actions, enemy, puissance?.PowerBonus ?? 0)
                    .ToArray();
                if (hits.Length == 0)
                    continue;

                decisions.Add(new IopBurstRuntimeDecision
                {
                    Target = enemy,
                    Evaluation = IopBurstPlanEvaluator.Evaluate(new IopBurstSnapshot
                    {
                        AvailableAp = Math.Max(0, context.Fighter.AP),
                        TargetLife = Math.Max(0, enemy.LifePoints),
                        Puissance = puissance,
                        Precipitation = precipitation,
                        Hits = hits
                    })
                });
            }

            var simpleLethal = decisions
                .Where(decision => decision.Evaluation != null
                    && decision.Evaluation.Kind == IopBurstPlanKind.SimpleTurn
                    && string.Equals(
                        decision.Evaluation.Reason,
                        "simple turn is lethal",
                        StringComparison.Ordinal))
                .OrderBy(decision => decision.Target?.LifePoints ?? int.MaxValue)
                .FirstOrDefault();
            if (simpleLethal != null)
                return simpleLethal;

            var chargedColere = decisions
                .Where(decision => decision.Evaluation?.Kind == IopBurstPlanKind.ChargedColere)
                .OrderByDescending(decision => decision.Evaluation.SelectedDamage)
                .FirstOrDefault();
            if (chargedColere != null)
                return chargedColere;

            return decisions
                .OrderByDescending(decision => decision.Evaluation?.Advantage ?? 0d)
                .ThenByDescending(decision => decision.Evaluation?.SelectedDamage ?? 0d)
                .FirstOrDefault()
                ?? new IopBurstRuntimeDecision
                {
                    Evaluation = IopBurstPlanEvaluator.Evaluate(null)
                };
        }

        private static IopBoostEffect BuildBoost(
            AdventurerContext context,
            AdventurerActions actions,
            int spellId,
            EffectsEnum effectId)
        {
            var spell = context.Fighter.GetSpell(spellId);
            var level = spell?.CurrentSpellLevel;
            var effect = level?.Effects?
                .FirstOrDefault(entry => entry != null && entry.EffectId == effectId);
            if (level == null || effect == null)
                return null;

            var value = GuaranteedEffectValue(effect);
            return new IopBoostEffect
            {
                SpellId = spellId,
                ApCost = (int)level.ApCost,
                PowerBonus = effectId == EffectsEnum.Effect_IncreaseDamage_138 ? value : 0,
                GrantedAp = effectId == EffectsEnum.Effect_AddAP_111 ? value : 0,
                Duration = effect.Duration,
                IsCastable = !actions.HasBuffFromSpell(context.Fighter, spellId)
                    && actions.CanCastFromCurrentCell(spellId, context.Fighter)
            };
        }

        private static IEnumerable<IopBurstHit> BuildHits(
            AdventurerContext context,
            AdventurerActions actions,
            FightActor target,
            int puissancePower)
        {
            var dominantSpells = new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(context));
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Spell?.CurrentSpellLevel == null
                    || facts.Semantic == null
                    || !dominantSpells.Contains(facts.SpellId)
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                var plan = actions.FindCastPlan(facts.SpellId, target);
                if (!IopBoostAdvisor.IsImmediateDamagePlan(plan)
                    || !actions.CanCastByHistory(facts.SpellId, plan.CastCell)
                    || actions.WouldHitAlly(facts.SpellId, plan.CastCell))
                {
                    continue;
                }

                var level = facts.Spell.CurrentSpellLevel;
                var normalDamage = AdventurerDamageEstimator.Estimate(
                    facts.Semantic,
                    context.Fighter,
                    target);
                var boostedDamage = puissancePower > 0
                    ? EstimateWithAdditionalPower(
                        facts.Semantic,
                        context.Fighter,
                        target,
                        puissancePower)
                    : normalDamage;
                var castsThisTurn = CountCastsThisRound(context.Fighter, facts.SpellId, null);
                var castsOnTarget = CountCastsThisRound(context.Fighter, facts.SpellId, target);
                var remainingPerTurn = RemainingCastLimit(
                    (int)level.MaxCastPerTurn,
                    castsThisTurn);
                var remainingPerTarget = RemainingCastLimit(
                    (int)level.MaxCastPerTarget,
                    castsOnTarget);
                if (level.MaxCastPerTurn > 0 && remainingPerTurn <= 0
                    || level.MaxCastPerTarget > 0 && remainingPerTarget <= 0)
                {
                    continue;
                }

                yield return new IopBurstHit
                {
                    SpellId = facts.SpellId,
                    ApCost = (int)level.ApCost,
                    DamageWithoutBoost = normalDamage,
                    DamagePer100Power = puissancePower > 0
                        ? Math.Max(0d, boostedDamage - normalDamage) * 100d / puissancePower
                        : 0d,
                    MaxCastPerTurn = remainingPerTurn,
                    MaxCastPerTarget = remainingPerTarget,
                    IsCastable = true,
                    IsChargedColere = facts.SpellId == ColereSpellId
                        && IopBoostAdvisor.HasChargedColereReady(context.Fighter),
                    IsCompatibleWithPrecipitation = facts.SpellId != ColereSpellId
                };
            }
        }

        private static int GuaranteedEffectValue(EffectBase effect)
        {
            var dice = effect as EffectDice;
            if (dice != null)
                return Math.Max(0, dice.Min);

            var integer = effect as EffectInteger;
            return Math.Max(0, integer?.Value ?? 0);
        }

        private static int CountCastsThisRound(
            FightActor fighter,
            int spellId,
            FightActor target)
        {
            if (fighter?.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return 0;

            var round = fighter.Fight.TimeLine.RoundNumber;
            return fighter.SpellHistory.GetEntries(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.SpellId == spellId
                    && entry.CastRound == round
                    && (target == null || entry.Target == target))
                .Count();
        }

        private static int RemainingCastLimit(int liveLimit, int alreadyCast)
        {
            return liveLimit > 0 ? Math.Max(0, liveLimit - alreadyCast) : 0;
        }

        private static int EstimateWithAdditionalPower(
            SpellSemantic semantic,
            FightActor caster,
            FightActor target,
            int additionalPower)
        {
            if (semantic == null || caster?.Stats == null || additionalPower <= 0)
                return AdventurerDamageEstimator.Estimate(semantic, caster, target);

            var total = 0d;
            foreach (var effect in semantic.Damages)
            {
                if (effect == null || effect.AverageValue <= 0)
                    continue;
                if (effect.IsPercent || effect.IsPerHPLost || effect.IsPerAP || effect.IsRemainingMP)
                {
                    total += effect.AverageValue;
                    continue;
                }

                var scaled = AdventurerDamageEstimator.ScaleWithCasterStats(
                    effect.AverageValue,
                    effect.Element,
                    caster.Stats);
                var multiplicator = caster.Stats.GetTotal(PlayerFields.DamageMultiplicator);
                var spellDonePercent = caster.Stats.GetTotal(PlayerFields.SpellDamageDonePercent);
                var added = effect.AverageValue * additionalPower / 100d
                    * ((100 + multiplicator) / 100d);
                if (spellDonePercent != 0)
                    added *= 1 + spellDonePercent / 100d;

                scaled += added;
                if (target?.Fight != null && target.Stats != null)
                    scaled = ApplyTargetResistances(scaled, effect.Element, target);
                total += Math.Max(0d, scaled);
            }

            foreach (var subSpell in semantic.SubSpells)
                total += subSpell?.Spell?.TotalAverageDamage ?? 0;
            return (int)Math.Round(total);
        }

        private static double ApplyTargetResistances(
            double damage,
            ElementType element,
            FightActor target)
        {
            var school = ToSchool(element);
            var percentResistance = Math.Min(
                target.CalculateTotalResistances(school, true, false),
                StatsFields.ResistanceLimit);
            var fixedResistance = Math.Min(
                target.CalculateTotalResistances(school, false, false),
                StatsFields.ResistanceLimit);
            return (1 - percentResistance / 100d)
                * Math.Max(0d, damage - fixedResistance);
        }

        private static EffectSchoolEnum ToSchool(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return EffectSchoolEnum.Fire;
                case ElementType.Water:
                    return EffectSchoolEnum.Water;
                case ElementType.Earth:
                    return EffectSchoolEnum.Earth;
                case ElementType.Air:
                    return EffectSchoolEnum.Air;
                default:
                    return EffectSchoolEnum.Neutral;
            }
        }
    }

    /// <summary>
    /// Copies only a proven boost advantage onto the normal candidate.  The
    /// score is the measured damage gain, never a fixed Iop bonus.
    /// </summary>
    public static class IopBurstSetupCandidateAdapter
    {
        public static void Apply(
            AdventurerCandidate candidate,
            IopBurstPlanEvaluation evaluation)
        {
            if (candidate == null
                || evaluation == null
                || evaluation.Advantage <= 0d
                || evaluation.SetupSpellId != candidate.SpellId
                || evaluation.Kind != IopBurstPlanKind.PuissanceThenBurst
                    && evaluation.Kind != IopBurstPlanKind.PrecipitationThenBurst)
            {
                return;
            }

            candidate.IsBuff = true;
            candidate.IsSetup = true;
            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = evaluation.Advantage;
            candidate.MechanicPayoffReason = evaluation.Reason;
            candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, evaluation.SelectedDamage);
            candidate.ExpectedPayoff = evaluation.SelectedDamage;
            candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
            candidate.PlannedSetupSpellId = evaluation.SetupSpellId;
            candidate.PlannedSetupApCost = evaluation.SetupApCost;
            candidate.PlannedFollowUpSpellId = evaluation.FollowUpSpellId;
            candidate.PlannedFollowUpApCost = evaluation.FollowUpApCost;
        }

        public static bool TryEvaluateAndApply(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context == null || context.Breed != PlayableBreedEnum.Iop)
                return true;
            if (candidate == null
                || candidate.SpellId != IopBurstRuntimeAdapter.PuissanceSpellId
                    && candidate.SpellId != IopBurstRuntimeAdapter.PrecipitationSpellId)
            {
                return false;
            }

            if (!IsVerified(context, candidate))
            {
                var decision = IopBurstRuntimeAdapter.Evaluate(context);
                candidate.TargetsCaster = candidate.Target == context.Fighter;
                Apply(candidate, decision.Evaluation);
            }

            return IsVerified(context, candidate);
        }

        public static bool IsVerified(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context == null || context.Breed != PlayableBreedEnum.Iop)
                return true;

            return candidate != null
                && (candidate.SpellId == IopBurstRuntimeAdapter.PuissanceSpellId
                    || candidate.SpellId == IopBurstRuntimeAdapter.PrecipitationSpellId)
                && candidate.TargetsCaster
                && candidate.IsBuff
                && candidate.IsSetup
                && candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore > 0d
                && candidate.FollowUpScore > 0d
                && candidate.ExpectedPayoff > 0d
                && candidate.PlannedSetupSpellId == candidate.SpellId
                && candidate.PlannedSetupApCost == candidate.ApCost
                && candidate.PlannedFollowUpSpellId > 0
                && candidate.PlannedFollowUpApCost > 0;
        }
    }
}

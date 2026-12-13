using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class HuppermageRuneProfile
    {
        public enum CombinationTiming
        {
            None,
            CurrentTurn,
            NextTurn
        }

        public enum CombinationEffectKind
        {
            DodgeLoss,
            ActionPointLoss,
            MovementPointLoss,
            RangeLoss,
            FinalDamageReduction,
            DamageTakenIncrease
        }

        public sealed class CombinationEffect
        {
            internal CombinationEffect(
                int effectSpellId,
                CombinationEffectKind kind,
                int magnitude)
            {
                EffectSpellId = effectSpellId;
                Kind = kind;
                Magnitude = magnitude;
            }

            public int EffectSpellId { get; }

            public CombinationEffectKind Kind { get; }

            public int Magnitude { get; }
        }

        public sealed class CombinationOpportunity
        {
            public CombinationOpportunity(
                FightActor target,
                AdventurerElement existingRune,
                AdventurerElement complement,
                int spellId,
                CombinationTiming timing,
                int damageAfterResistance,
                double pairEffectValue,
                AdventurerCastPlan plan = null)
            {
                Target = target;
                ExistingRune = existingRune;
                Complement = complement;
                SpellId = spellId;
                Timing = timing;
                DamageAfterResistance = Math.Max(0, damageAfterResistance);
                PairEffectValue = Math.Max(0d, pairEffectValue);
                Plan = plan;
            }

            public FightActor Target { get; }

            public AdventurerElement ExistingRune { get; }

            public AdventurerElement Complement { get; }

            public int SpellId { get; }

            public CombinationTiming Timing { get; }

            public int DamageAfterResistance { get; }

            public double PairEffectValue { get; }

            public double TotalValue => DamageAfterResistance + PairEffectValue;

            public AdventurerCastPlan Plan { get; }
        }

        public sealed class CombinationDecision
        {
            internal CombinationDecision(
                IEnumerable<CombinationOpportunity> opportunities,
                double drainValue,
                bool drainIsLethal,
                int drainRuneCount = 0)
            {
                var available = (opportunities ?? Enumerable.Empty<CombinationOpportunity>())
                    .Where(opportunity => opportunity != null
                        && opportunity.Timing != CombinationTiming.None)
                    .OrderByDescending(opportunity => opportunity.TotalValue)
                    .ThenBy(opportunity => opportunity.Timing == CombinationTiming.CurrentTurn ? 0 : 1)
                    .ThenBy(opportunity => opportunity.SpellId)
                    .ToList();

                BestCombination = available.FirstOrDefault();
                BestCurrentTurnCombination = available.FirstOrDefault(
                    opportunity => opportunity.Timing == CombinationTiming.CurrentTurn);
                var strategicDrain = EstimateDrainStrategicValue(drainValue, drainRuneCount);
                UseDrain = drainIsLethal
                    || BestCombination == null
                    || strategicDrain >= BestCombination.TotalValue;
            }

            public CombinationOpportunity BestCombination { get; }

            public CombinationOpportunity BestCurrentTurnCombination { get; }

            public bool UseDrain { get; }
        }

        public sealed class ImprintDecision
        {
            internal ImprintDecision(bool useImprint, double score, string rejectionReason)
            {
                UseImprint = useImprint;
                Score = Math.Max(0d, score);
                RejectionReason = rejectionReason;
            }

            public bool UseImprint { get; }

            public double Score { get; }

            public string RejectionReason { get; }
        }

        public const int RuneFire = 290;
        public const int RuneWater = 291;
        public const int RuneEarth = 292;
        public const int RuneAir = 293;

        public const int CycleElemental = 13722;
        public const int DrainElemental = 13672;
        public const int Imprint = 13697;

        public static CombinationDecision Decide(
            IEnumerable<CombinationOpportunity> opportunities,
            double drainValue,
            bool drainIsLethal,
            int drainRuneCount = 0)
        {
            return new CombinationDecision(
                opportunities,
                drainValue,
                drainIsLethal,
                drainRuneCount);
        }

        public static double EstimateDrainStrategicValue(double drainDamage, int runeCount)
        {
            if (drainDamage <= 0d)
                return 0d;

            // Drain Elemental steals 100 of each rune's characteristic for 2
            // turns. Raw spell damage alone massively under-values it versus
            // Lame Astrale / Ether, so the planner never closes to range 1.
            return Math.Max(0d, drainDamage) + Math.Max(0, runeCount) * 120d;
        }

        public static ImprintDecision DecideImprint(
            int elementalStateTargetCount,
            int newRuneTargetCount,
            double imprintPlanValue,
            double simpleActionValue)
        {
            if (elementalStateTargetCount <= 0)
            {
                return new ImprintDecision(
                    false,
                    0d,
                    "huppermage imprint requires elemental state");
            }

            if (newRuneTargetCount <= 0)
            {
                return new ImprintDecision(
                    false,
                    0d,
                    "huppermage imprint would not create a new rune");
            }

            var concretePlanValue = Math.Max(0d, imprintPlanValue);
            var baselineValue = Math.Max(0d, simpleActionValue);
            if (concretePlanValue <= 0d)
            {
                return new ImprintDecision(
                    false,
                    0d,
                    "huppermage imprint has no proven same-turn rune payoff");
            }

            if (concretePlanValue <= baselineValue)
            {
                return new ImprintDecision(
                    false,
                    0d,
                    "huppermage imprint is weaker than simple action");
            }

            return new ImprintDecision(
                true,
                concretePlanValue - baselineValue,
                null);
        }

        internal static int CountElementalStateTargets(IEnumerable<FightActor> targets)
        {
            return (targets ?? Enumerable.Empty<FightActor>())
                .Count(target => target != null
                    && (target.HasState(RuneFire)
                        || target.HasState(RuneWater)
                        || target.HasState(RuneEarth)
                        || target.HasState(RuneAir)));
        }

        internal static int CountNewImprintRuneTargets(
            FightActor fighter,
            IEnumerable<FightActor> targets)
        {
            var stateTargets = (targets ?? Enumerable.Empty<FightActor>())
                .Where(target => target?.Cell != null
                    && (target.HasState(RuneFire)
                        || target.HasState(RuneWater)
                        || target.HasState(RuneEarth)
                        || target.HasState(RuneAir)))
                .ToArray();
            if (stateTargets.Length == 0)
                return 0;

            var fight = fighter?.Team?.Fight;
            if (fight == null)
                return stateTargets.Length;

            var ownedRuneCells = new HashSet<short>(fight.GetTriggers()
                .OfType<Rune>()
                .Where(rune => rune.Caster == fighter && rune.CenterCell != null)
                .Select(rune => rune.CenterCell.Id));
            return stateTargets.Count(target => !ownedRuneCells.Contains(target.Cell.Id));
        }

        public static CombinationEffect GetCombinationEffect(
            AdventurerElement first,
            AdventurerElement second)
        {
            if (IsPair(first, second, AdventurerElement.Fire, AdventurerElement.Water))
                return new CombinationEffect(6419, CombinationEffectKind.DodgeLoss, 50);
            if (IsPair(first, second, AdventurerElement.Fire, AdventurerElement.Air))
                return new CombinationEffect(6420, CombinationEffectKind.ActionPointLoss, 3);
            if (IsPair(first, second, AdventurerElement.Water, AdventurerElement.Earth))
                return new CombinationEffect(6421, CombinationEffectKind.MovementPointLoss, 2);
            if (IsPair(first, second, AdventurerElement.Earth, AdventurerElement.Air))
                return new CombinationEffect(6422, CombinationEffectKind.RangeLoss, 3);
            if (IsPair(first, second, AdventurerElement.Water, AdventurerElement.Air))
                return new CombinationEffect(6423, CombinationEffectKind.FinalDamageReduction, 25);
            if (IsPair(first, second, AdventurerElement.Fire, AdventurerElement.Earth))
                return new CombinationEffect(6424, CombinationEffectKind.DamageTakenIncrease, 20);

            return null;
        }

        public static double EstimatePairEffectValue(
            AdventurerElement first,
            AdventurerElement second,
            FightActor target)
        {
            var effect = GetCombinationEffect(first, second);
            if (effect == null || target == null)
                return 0d;

            switch (effect.Kind)
            {
                case CombinationEffectKind.DodgeLoss:
                    return effect.Magnitude * 0.5d;
                case CombinationEffectKind.ActionPointLoss:
                    return Math.Min(effect.Magnitude, Math.Max(0, target.AP)) * 18d;
                case CombinationEffectKind.MovementPointLoss:
                    return Math.Min(effect.Magnitude, Math.Max(0, target.MP)) * 18d;
                case CombinationEffectKind.RangeLoss:
                    return effect.Magnitude * 12d;
                case CombinationEffectKind.FinalDamageReduction:
                    return effect.Magnitude + Math.Min(30d, Math.Max(0, target.AP) * 3d);
                case CombinationEffectKind.DamageTakenIncrease:
                    return effect.Magnitude + Math.Min(30d, Math.Max(0, target.LifePoints) * 0.02d);
                default:
                    return 0d;
            }
        }

        private static bool IsPair(
            AdventurerElement first,
            AdventurerElement second,
            AdventurerElement expectedFirst,
            AdventurerElement expectedSecond)
        {
            return (first == expectedFirst && second == expectedSecond)
                || (first == expectedSecond && second == expectedFirst);
        }

        public static int[] GetCombinationSetupSpells(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire: return new[] { 13718, 13666 };
                case AdventurerElement.Water: return new[] { 13717, 13667 };
                case AdventurerElement.Earth: return new[] { 13725, 13668 };
                case AdventurerElement.Air: return new[] { 13712, 13669 };
                default: return new int[0];
            }
        }

        public sealed class Profile
        {
            public bool Fire { get; private set; }
            public bool Water { get; private set; }
            public bool Earth { get; private set; }
            public bool Air { get; private set; }

            public int Count
            {
                get
                {
                    var count = 0;
                    if (Fire) count++;
                    if (Water) count++;
                    if (Earth) count++;
                    if (Air) count++;
                    return count;
                }
            }

            public bool Has(AdventurerElement element)
            {
                switch (element)
                {
                    case AdventurerElement.Fire: return Fire;
                    case AdventurerElement.Water: return Water;
                    case AdventurerElement.Earth: return Earth;
                    case AdventurerElement.Air: return Air;
                    default: return false;
                }
            }

            public static Profile Read(AdventurerActions actions, FightActor target)
            {
                return new Profile
                {
                    Fire = actions.HasState(target, RuneFire),
                    Water = actions.HasState(target, RuneWater),
                    Earth = actions.HasState(target, RuneEarth),
                    Air = actions.HasState(target, RuneAir)
                };
            }
        }
    }
}

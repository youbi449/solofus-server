using System;
using Stump.Server.WorldServer.Database.Effects;

namespace Stump.Server.WorldServer.Game.Exchanges.Craft.Runes
{
    public enum SmithMagicOutcome
    {
        CriticalSuccess,
        NeutralSuccess,
        CriticalFailure
    }

    public sealed class SmithMagicChances
    {
        public SmithMagicChances(double criticalSuccess, double neutralSuccess, double criticalFailure)
        {
            CriticalSuccess = criticalSuccess;
            NeutralSuccess = neutralSuccess;
            CriticalFailure = criticalFailure;
        }

        public double CriticalSuccess { get; }

        public double NeutralSuccess { get; }

        public double CriticalFailure { get; }
    }

    public static class SmithMagicRules
    {
        public const double MaximumOverOrExoticPower = 101;
        public const double HeavyExoticRunePower = 20;

        public static SmithMagicOutcome ResolveOutcome(int roll, SmithMagicChances chances)
        {
            if (roll < 1 || roll > 100)
                throw new ArgumentOutOfRangeException(nameof(roll), "Le tirage doit être compris entre 1 et 100.");

            if (chances == null)
                throw new ArgumentNullException(nameof(chances));

            if (roll <= chances.CriticalSuccess)
                return SmithMagicOutcome.CriticalSuccess;

            if (roll <= chances.CriticalSuccess + chances.NeutralSuccess)
                return SmithMagicOutcome.NeutralSuccess;

            return SmithMagicOutcome.CriticalFailure;
        }

        public static SmithMagicChances ApplyHeavyExoticRule(
            bool isExotic,
            double runePower,
            SmithMagicChances calculated)
        {
            if (calculated == null)
                throw new ArgumentNullException(nameof(calculated));

            return isExotic && runePower > HeavyExoticRunePower
                ? new SmithMagicChances(1, 0, 99)
                : calculated;
        }

        public static SmithMagicChances NormalizeForPercentRoll(SmithMagicChances chances)
        {
            if (chances == null)
                throw new ArgumentNullException(nameof(chances));

            var criticalEnd = Math.Max(0, Math.Min(100, (int)Math.Floor(chances.CriticalSuccess)));
            var neutralEnd = Math.Max(
                criticalEnd,
                Math.Min(100, (int)Math.Floor(chances.CriticalSuccess + chances.NeutralSuccess)));

            return new SmithMagicChances(
                criticalEnd,
                neutralEnd - criticalEnd,
                100 - neutralEnd);
        }

        public static bool CanAddNaturalRune(double currentPower, double maximumNaturalPower, double runePower)
        {
            var resultingOverPower = Math.Max(0, currentPower + runePower - maximumNaturalPower);
            return resultingOverPower <= MaximumOverOrExoticPower;
        }

        public static bool CanAddExoticPower(double currentExoticPower, double runePower)
        {
            return currentExoticPower + runePower <= MaximumOverOrExoticPower;
        }

        public static bool CanApplyTranscendence(bool hasOverOrExotic, bool isLocked)
        {
            return !hasOverOrExotic && !isLocked;
        }

        /// <summary>
        /// Niveau de risque de perte affiché par ligne d'effet dans l'aperçu d'aide.
        /// Reflète la mécanique de DeBoostEffect : exotique perdu en priorité (3), puis
        /// overmax (2), puis les autres lignes (1) ; la ligne ciblée par la rune ne peut
        /// pas être choisie comme perte (0). Si aucune perte n'est possible, tout est sûr.
        /// </summary>
        public static byte ComputeLossRiskLevel(byte flag, bool isTargetLine, bool lossPossible)
        {
            if (!lossPossible || isTargetLine)
                return 0;

            if ((flag & 2) != 0)
                return 3;

            if ((flag & 1) != 0)
                return 2;

            return 1;
        }

        public static int ApplyRuneBoostDelta(int currentValue, int runeValue, EffectTemplate template, bool decrease)
        {
            var sign = template != null && template.BonusType == -1 ? -1 : 1;
            var delta = sign * runeValue;
            return decrease ? currentValue - delta : currentValue + delta;
        }
    }
}

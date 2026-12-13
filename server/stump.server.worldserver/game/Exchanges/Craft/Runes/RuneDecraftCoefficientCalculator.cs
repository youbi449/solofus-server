using System;

namespace Stump.Server.WorldServer.Game.Exchanges.Craft.Runes
{
    public static class RuneDecraftCoefficientCalculator
    {
        public static double Calculate(
            bool isCraftable,
            int recentSameItemCount,
            int recentDistinctItemsInBand,
            double craftedBaseCoefficient,
            double droppedBaseCoefficient,
            double minimumRepetitionMultiplier)
        {
            var baseCoefficient = isCraftable ? craftedBaseCoefficient : droppedBaseCoefficient;
            var repetitionMultiplier = GetRepetitionMultiplier(recentSameItemCount, minimumRepetitionMultiplier);
            var diversityMultiplier = GetDiversityMultiplier(recentDistinctItemsInBand);

            return Math.Max(0.01, baseCoefficient * repetitionMultiplier * diversityMultiplier);
        }

        public static double GetRepetitionMultiplier(int recentSameItemCount, double minimumMultiplier)
        {
            double multiplier;

            if (recentSameItemCount < 5)
                multiplier = 1;
            else if (recentSameItemCount < 10)
                multiplier = 0.85;
            else if (recentSameItemCount < 20)
                multiplier = 0.70;
            else
                multiplier = 0.55;

            return Math.Max(minimumMultiplier, multiplier);
        }

        public static double GetDiversityMultiplier(int recentDistinctItemsInBand)
        {
            if (recentDistinctItemsInBand >= 5)
                return 1.20;

            if (recentDistinctItemsInBand >= 3)
                return 1.10;

            return 1;
        }
    }
}

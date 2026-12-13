using System;

namespace Stump.Server.WorldServer.Game.Arena
{
    public class ArenaRankFormulas
    {
        public const int KFactor = 32;
        private const double ArenaWinExperienceLevel1To100Ratio = 0.30d;
        private const double ArenaWinExperienceLevel101To189Ratio = 0.20d;
        private const double ArenaWinExperienceLevel190To199Ratio = 0.01d;
        private const double ArenaWinExperienceOneVsOneRatio = 0.50d;

        public static double GetWinningChances(int currentRank, int opposantRank)
        {
            return 1/(1 + Math.Pow(10d,(opposantRank - currentRank)/400d));
        }

        public static int AdjustRank(int currentRank, int opposantRank, bool won)
        {
            var rank = (int)(currentRank + KFactor*((won ? 1 : 0) - GetWinningChances(currentRank, opposantRank)));

            return rank > 0 ? rank : 0;
        }

        public static int ComputeWinExperience(ushort level, long lowerBoundExperience, long upperBoundExperience, int arenaMode)
        {
            if (level >= 200)
                return 0;

            var levelSpan = upperBoundExperience - lowerBoundExperience;
            if (levelSpan <= 0)
                return 1;

            var rewardRatio = GetWinExperienceRatio(level);
            var reward = Math.Floor(levelSpan * rewardRatio);
            if (arenaMode == 1)
                reward = Math.Floor(reward * ArenaWinExperienceOneVsOneRatio);

            return Math.Max(1, (int)Math.Min(int.MaxValue, reward));
        }

        private static double GetWinExperienceRatio(ushort level)
        {
            if (level <= 100)
                return ArenaWinExperienceLevel1To100Ratio;

            if (level < 190)
                return ArenaWinExperienceLevel101To189Ratio;

            return ArenaWinExperienceLevel190To199Ratio;
        }
    }
}

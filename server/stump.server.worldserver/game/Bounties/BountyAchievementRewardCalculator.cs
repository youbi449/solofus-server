using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Achievements;

namespace Stump.Server.WorldServer.Game.Bounties
{
    internal static class BountyAchievementRewardCalculator
    {
        private const double RewardScaleCap = 1.5d;
        private const double RewardReducedScale = 0.7d;

        private static readonly Regex BountyCriterionRegex =
            new Regex(@"(?<id>BC|BA|BG|BT|BR|BP)\s*[<=>]\s*(?<threshold>\d+)(?:\s*,\s*(?<extra>\d+))?",
                RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsBountyAchievement(AchievementTemplate achievement)
        {
            if (achievement == null)
                return false;

            if (BountyAchievementConstants.IsBountyCategory(achievement.CategoryId))
                return true;

            return GetCriteria(achievement).Any(IsBountyCriterion);
        }

        public static int GetKamasReward(AchievementTemplate achievement, WorldClient client)
        {
            var profile = BuildProfile(achievement);
            var level = profile.EffectiveLevel;
            var baseValue = Math.Pow(level, 2) + 20d * level - 20d;

            return Math.Max(0, (int)Math.Floor(baseValue * GetKamasRatio(achievement)));
        }

        public static int GetExperienceReward(AchievementTemplate achievement, WorldClient client)
        {
            var profile = BuildProfile(achievement);
            var level = profile.EffectiveLevel;
            var reward = GetFixedExperienceReward(level) * GetExperienceRatio(achievement);

            return Math.Max(0, (int)Math.Floor(reward));
        }

        public static int GetEffectiveLevel(AchievementTemplate achievement)
        {
            return BuildProfile(achievement).EffectiveLevel;
        }

        public static double GetKamasRatio(AchievementTemplate achievement)
        {
            var profile = BuildProfile(achievement);
            var multiplier = Clamp(0.18d + profile.SizeScore * 0.08d, 0.22d, 0.85d);

            return multiplier * Math.Max(0d, Rates.KamasRate);
        }

        public static double GetExperienceRatio(AchievementTemplate achievement)
        {
            var profile = BuildProfile(achievement);
            return GetExperienceRatio(profile);
        }

        public static double GetDisplayExperienceRatio(AchievementTemplate achievement, WorldClient client)
        {
            var profile = BuildProfile(achievement);
            var serverReward = GetFixedExperienceReward(profile.EffectiveLevel) * GetExperienceRatio(profile);
            var playerLevel = client?.Character != null
                ? Math.Max(1, Math.Min(200, (int)client.Character.Level))
                : profile.EffectiveLevel;
            var clientBaseReward = GetExperienceRewardForLevel(profile.EffectiveLevel, playerLevel, 1d);
            var clientXpMultiplier = Math.Max(0d, Rates.XpRate);

            if (clientBaseReward <= 0d || clientXpMultiplier <= 0d)
                return GetExperienceRatio(profile);

            return serverReward / (clientBaseReward * clientXpMultiplier);
        }

        public static int ResolveEffectiveLevel(uint categoryId, uint points, uint templateLevel, IEnumerable<string> criteria)
        {
            var profile = BuildProfile(categoryId, points, templateLevel, criteria);
            return profile.EffectiveLevel;
        }

        public static double ResolveSizeScore(uint points, IEnumerable<string> criteria)
        {
            var profile = BuildProfile(0, points, 0, criteria);
            return profile.SizeScore;
        }

        public static int ResolveExperienceReward(uint categoryId, uint points, uint templateLevel,
            IEnumerable<string> criteria, int playerLevel)
        {
            var profile = BuildProfile(categoryId, points, templateLevel, criteria);
            var reward = GetFixedExperienceReward(profile.EffectiveLevel) * GetExperienceRatio(profile);

            return Math.Max(0, (int)Math.Floor(reward));
        }

        private static RewardProfile BuildProfile(AchievementTemplate achievement)
        {
            return BuildProfile(
                achievement != null ? achievement.CategoryId : 0,
                achievement != null ? achievement.Points : 0,
                achievement != null ? achievement.Level : 0,
                GetCriteria(achievement));
        }

        private static RewardProfile BuildProfile(uint categoryId, uint points, uint templateLevel, IEnumerable<string> criteria)
        {
            var matches = criteria
                .Where(criterion => !string.IsNullOrWhiteSpace(criterion))
                .SelectMany(ParseBountyCriteria)
                .ToArray();

            var maxThreshold = matches.Length > 0 ? matches.Max(match => match.Threshold) : 0;
            var objectiveCount = Math.Max(1, matches.Length);
            var maxRarityRank = matches
                .Where(match => string.Equals(match.Identifier, "BR", StringComparison.OrdinalIgnoreCase))
                .Select(match => match.Extra)
                .DefaultIfEmpty(0)
                .Max();

            var levelFromPoints = 10d + points * 1.25d;
            var levelFromThreshold = 5d + Math.Sqrt(maxThreshold + 1d) * 6.2d;
            var levelFromRarity = maxRarityRank > 0 ? 20d + maxRarityRank * 40d : 0d;
            var fallbackLevel = Math.Max(levelFromPoints, Math.Max(levelFromThreshold, levelFromRarity));

            // Bounty templates currently ship as Level=1, which is a placeholder for every tier.
            var effectiveLevel = templateLevel > 1 ? (int)templateLevel : (int)Math.Round(fallbackLevel);
            effectiveLevel = Math.Max(1, Math.Min(200, effectiveLevel));

            var sizeScore =
                1d +
                Math.Log10(maxThreshold + 2d) * 0.9d +
                points / 60d +
                Math.Max(0, objectiveCount - 1) * 0.25d +
                maxRarityRank * 0.35d;

            return new RewardProfile
            {
                EffectiveLevel = effectiveLevel,
                SizeScore = Clamp(sizeScore, 1d, 8d)
            };
        }

        private static IEnumerable<string> GetCriteria(AchievementTemplate achievement)
        {
            if (achievement?.Objectives == null)
                return Enumerable.Empty<string>();

            return achievement.Objectives
                .Where(objective => objective != null)
                .Select(objective => objective.Criterion)
                .Where(criterion => !string.IsNullOrWhiteSpace(criterion));
        }

        private static IEnumerable<BountyCriterionMatch> ParseBountyCriteria(string criterion)
        {
            foreach (Match match in BountyCriterionRegex.Matches(criterion ?? string.Empty))
            {
                int threshold;
                if (!int.TryParse(match.Groups["threshold"].Value, out threshold))
                    continue;

                int extra = 0;
                int.TryParse(match.Groups["extra"].Value, out extra);

                yield return new BountyCriterionMatch
                {
                    Identifier = match.Groups["id"].Value.ToUpperInvariant(),
                    Threshold = threshold,
                    Extra = extra
                };
            }
        }

        private static bool IsBountyCriterion(string criterion)
        {
            return BountyCriterionRegex.IsMatch(criterion ?? string.Empty);
        }

        private static double GetFixedExperienceReward(int level)
        {
            return level * Math.Pow(100d + 2d * level, 2d) / 20d;
        }

        private static double GetExperienceRewardForLevel(int effectiveLevel, int playerLevel, double experienceRatio)
        {
            if (playerLevel > effectiveLevel)
            {
                var rewardLevel = Math.Min(playerLevel, (int)(effectiveLevel * RewardScaleCap));

                return (1d - RewardReducedScale) * GetFixedExperienceReward(effectiveLevel) * experienceRatio +
                       RewardReducedScale * GetFixedExperienceReward(rewardLevel) * experienceRatio;
            }

            return GetFixedExperienceReward(playerLevel) * experienceRatio;
        }

        private static double GetExperienceRatio(RewardProfile profile)
        {
            var multiplier = Clamp(0.001d + profile.SizeScore * 0.00045d, 0.0015d, 0.005d);

            return multiplier * Math.Max(0d, Rates.XpRate);
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private struct BountyCriterionMatch
        {
            public string Identifier;
            public int Threshold;
            public int Extra;
        }

        private struct RewardProfile
        {
            public int EffectiveLevel;
            public double SizeScore;
        }
    }
}

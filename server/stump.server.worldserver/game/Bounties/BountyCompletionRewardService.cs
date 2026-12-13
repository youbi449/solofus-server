using System;
using System.Globalization;
using System.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Handlers.Characters;

namespace Stump.Server.WorldServer.Game.Bounties
{
    internal static class BountyCompletionRewardService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

        private const int BaseKamas = 500;
        private const int KamasPerZoneLevel = 30;
        private const int BaseExperience = 300;
        private const double ExperienceZoneFactor = 14d;
        private const double ExperienceZoneExponent = 1.18d;
        private const long MinimumExperienceReward = 75;
        private const int HighLevelGraceLevels = 10;
        private const double HighLevelPenaltyExponent = 0.65d;
        private const double MinimumHighLevelRewardMultiplier = 0.15d;
        private const double HuntingSeriesMilestoneBonusMultiplier = 0.25d;
        private const double DungeonCompletionRewardMultiplier = 0.75d;

        public static BountyCompletionReward CalculateReward(Character character, BountySlotRecord contract)
        {
            if (contract == null)
                return BountyCompletionReward.Empty;

            var zoneLevel = ResolveZoneLevel(contract);
            var characterLevel = character != null ? character.Level : zoneLevel;
            // SOLOFUS: reputation rank follows the contract's destination area so
            // world-scope (city board) contracts earn their zone bonus.
            var rank = character != null ? BountyReputationService.GetRank(character, contract.EffectiveSubAreaId) : 0;
            var experience = BountyReputationService.ApplyRewardBonus(
                ResolveExperienceReward(contract.Rarity, zoneLevel, characterLevel), rank);
            var kamas = BountyReputationService.ApplyRewardBonus(
                ResolveKamasReward(contract.Rarity, zoneLevel, characterLevel), rank);

            var objectiveMultiplier = GetObjectiveCompletionRewardMultiplier(contract.ObjectiveTypeEnum);
            experience = ScaleExperience(experience, objectiveMultiplier);
            kamas = ScaleKamas(kamas, objectiveMultiplier);

            if (contract.IsHuntingSeries)
            {
                var seriesMultiplier = GetHuntingSeriesRewardMultiplier(contract.SeriesBatch);
                experience = ScaleExperience(experience, seriesMultiplier);
                kamas = ScaleKamas(kamas, seriesMultiplier);
            }

            return new BountyCompletionReward(contract.Rarity, zoneLevel, experience, kamas,
                BountyReputationService.GetRewardBonusPercent(rank));
        }

        internal static double GetObjectiveCompletionRewardMultiplier(BountyObjectiveType objectiveType)
        {
            return objectiveType == BountyObjectiveType.DefeatDungeon
                ? DungeonCompletionRewardMultiplier
                : 1d;
        }

        internal static double GetHuntingSeriesRewardMultiplier(int seriesBatch)
        {
            switch (Math.Max(1, Math.Min(4, seriesBatch)))
            {
                case 2: return 1.1d;
                case 3: return 1.2d;
                case 4: return 1.35d;
                default: return 1d;
            }
        }

        internal static BountyCompletionReward CalculateHuntingSeriesMilestoneBonus(
            Character character, BountySlotRecord contract)
        {
            if (contract == null || !contract.IsHuntingSeries || contract.IsHuntingSeriesFinal)
                return BountyCompletionReward.Empty;

            var reward = CalculateReward(character, contract);
            var bonusMultiplier = HuntingSeriesMilestoneBonusMultiplier +
                                  Math.Max(0, Math.Min(2, contract.SeriesBatch - 1)) * 0.10d;
            return new BountyCompletionReward(
                reward.Rarity,
                reward.ZoneLevel,
                ScaleExperience(reward.Experience, bonusMultiplier),
                ScaleKamas(reward.Kamas, bonusMultiplier),
                reward.ReputationBonusPercent);
        }

        internal static BountyCompletionReward GrantHuntingSeriesMilestoneBonus(
            Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null)
                return BountyCompletionReward.Empty;

            var bonus = CalculateHuntingSeriesMilestoneBonus(character, contract);
            if (!bonus.HasAnyReward)
                return bonus;

            if (bonus.Kamas > 0)
                character.Inventory.AddKamas(bonus.Kamas);
            if (bonus.Experience > 0)
                character.AddExperienceWithoutImmediateSave(bonus.Experience);
            character.RefreshStats();
            character.SendServerMessage(string.Format(
                "Palier {0} atteint : bonus de série de {1} kamas et {2} XP.",
                contract.SeriesBatch, bonus.Kamas, bonus.Experience));
            Logger.Info("[BountyCompletionRewardService] Character {0} reached hunting series milestone {1}: +{2} XP, +{3} kamas",
                character.Name, contract.SeriesBatch, bonus.Experience, bonus.Kamas);
            return bonus;
        }

        private static long ScaleExperience(long value, double multiplier)
        {
            return value <= 0 ? 0 : (long)Math.Floor(value * multiplier);
        }

        private static ulong ScaleKamas(ulong value, double multiplier)
        {
            return value == 0 ? 0 : (ulong)Math.Floor(value * multiplier);
        }

        public static BountyCompletionReward GrantReward(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null)
                return BountyCompletionReward.Empty;

            var reward = CalculateReward(character, contract);
            if (reward.Kamas > 0)
            {
                character.Inventory.AddKamas(reward.Kamas);
                if (character.Client != null)
                {
                    character.SendInformationMessage(
                        TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE,
                        45,
                        reward.Kamas);
                }
            }

            if (reward.Experience > 0)
            {
                // A level-up normally queues a full character save immediately.
                // During a bounty turn-in that save blocks the IO queue before the
                // bounty completion queries have finished. Queue it at the end.
                character.AddExperienceWithoutImmediateSave(reward.Experience);
                if (character.Client != null)
                {
                    CharacterHandler.SendCharacterExperienceGainMessage(
                        character.Client, (ulong)reward.Experience, 0UL, 0UL, 0UL);
                }
            }

            character.RefreshStats();

            if (reward.ReputationBonusPercent > 0)
            {
                character.SendServerMessage(string.Format(
                    "Bonus reputation bounty de zone: +{0}% applique aux kamas et a l'XP de cette prime.",
                    reward.ReputationBonusPercent));
            }

            Logger.Info("[BountyCompletionRewardService] Character {0} completed bounty {1}: +{2} XP, +{3} kamas (rarity {4}, zone level {5})",
                character.Name, contract.Id, reward.Experience, reward.Kamas, reward.Rarity, reward.ZoneLevel);

            return reward;
        }

        public static string FormatReward(BountyCompletionReward reward)
        {
            if (!reward.HasAnyReward)
                return "aucune prime directe";

            if (reward.Experience > 0 && reward.Kamas > 0)
            {
                return string.Format(FrenchCulture, "{0:N0} kamas et {1:N0} XP",
                    reward.Kamas, reward.Experience);
            }

            if (reward.Kamas > 0)
                return string.Format(FrenchCulture, "{0:N0} kamas", reward.Kamas);

            return string.Format(FrenchCulture, "{0:N0} XP", reward.Experience);
        }

        public static ulong ResolveKamasReward(BountyRarity rarity, int zoneLevel)
        {
            var safeZoneLevel = Math.Max(1, Math.Min(200, zoneLevel));
            var baseValue = BaseKamas + safeZoneLevel * KamasPerZoneLevel;
            return (ulong)Math.Floor(baseValue * GetKamasMultiplier(rarity));
        }

        public static ulong ResolveKamasReward(BountyRarity rarity, int zoneLevel, int characterLevel)
        {
            var rawReward = ResolveKamasReward(rarity, zoneLevel);
            var multiplier = ResolveCharacterLevelRewardMultiplier(zoneLevel, characterLevel);

            return (ulong)Math.Floor(rawReward * multiplier);
        }

        public static long ResolveExperienceReward(BountyRarity rarity, int zoneLevel)
        {
            var safeZoneLevel = Math.Max(1, Math.Min(200, zoneLevel));
            var baseValue = BaseExperience + Math.Pow(safeZoneLevel, ExperienceZoneExponent) * ExperienceZoneFactor;
            var reward = (long)Math.Floor(baseValue * GetExperienceMultiplier(rarity));

            return Math.Max(MinimumExperienceReward, reward);
        }

        public static long ResolveExperienceReward(BountyRarity rarity, int zoneLevel, int characterLevel)
        {
            var rawReward = ResolveExperienceReward(rarity, zoneLevel);
            var multiplier = ResolveCharacterLevelRewardMultiplier(zoneLevel, characterLevel);
            var reward = (long)Math.Floor(rawReward * multiplier);

            return reward > 0 ? Math.Max(MinimumExperienceReward, reward) : 0;
        }

        public static double ResolveCharacterLevelRewardMultiplier(int zoneLevel, int characterLevel)
        {
            var safeZoneLevel = Math.Max(1, Math.Min(200, zoneLevel));
            var safeCharacterLevel = Math.Max(1, Math.Min(200, characterLevel));
            var freeLevelCeiling = safeZoneLevel + HighLevelGraceLevels;

            if (safeCharacterLevel <= freeLevelCeiling)
                return 1d;

            var ratio = (double)freeLevelCeiling / safeCharacterLevel;
            var multiplier = Math.Pow(ratio, HighLevelPenaltyExponent);

            return Math.Max(MinimumHighLevelRewardMultiplier, Math.Min(1d, multiplier));
        }

        private static int ResolveZoneLevel(BountySlotRecord contract)
        {
            try
            {
                if (contract.IsHuntingSeriesFinal && contract.EffectiveZoneLevel > 0)
                    return Math.Max(1, Math.Min(200, contract.EffectiveZoneLevel));

                // SOLOFUS: resolve from the destination sub-area so city-board
                // contracts scale on the zone they send the player to.
                return BountyLootManager.Instance.GetAreaLevel(0, contract.EffectiveSubAreaId);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyCompletionRewardService] Could not resolve zone level for SubArea {0}", contract.EffectiveSubAreaId);
                return 1;
            }
        }

        private static double GetKamasMultiplier(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return 0.8d;
                case BountyRarity.Rare: return 1.5d;
                case BountyRarity.Epic: return 3.0d;
                case BountyRarity.Legendary: return 5.5d;
                default: return 0.8d;
            }
        }

        private static double GetExperienceMultiplier(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return 1.0d;
                case BountyRarity.Rare: return 1.8d;
                case BountyRarity.Epic: return 3.4d;
                case BountyRarity.Legendary: return 6.0d;
                default: return 1.0d;
            }
        }

    }

    internal struct BountyCompletionReward
    {
        public static readonly BountyCompletionReward Empty = new BountyCompletionReward(BountyRarity.Common, 1, 0, 0);

        public BountyCompletionReward(BountyRarity rarity, int zoneLevel, long experience, ulong kamas, int reputationBonusPercent = 0)
        {
            Rarity = rarity;
            ZoneLevel = zoneLevel;
            Experience = experience;
            Kamas = kamas;
            ReputationBonusPercent = reputationBonusPercent;
        }

        public BountyRarity Rarity { get; }
        public int ZoneLevel { get; }
        public long Experience { get; }
        public ulong Kamas { get; }
        public int ReputationBonusPercent { get; }
        public bool HasAnyReward => Experience > 0 || Kamas > 0;
    }

    internal static class BountyCraftProgressionService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private const int CraftJobProgressionGraceLevels = 10;
        private const double OutleveledCraftPenaltyExponent = 1.35d;
        private const double MinimumOutleveledCraftMultiplier = 0.02d;
        private const long MinimumRelevantCraftJobExperience = 5;

        public static long TryGrantCraftJobExperience(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null || contract.ObjectiveTypeEnum != BountyObjectiveType.CraftItems)
                return 0;

            var totalGranted = 0L;
            foreach (var target in contract.Targets ?? Enumerable.Empty<BountyTarget>())
            {
                if (!JobManager.Instance.Recipes.TryGetValue(target.MonsterId, out var recipe) || recipe == null)
                    continue;

                if (recipe.JobId == (int)JobEnum.BASE)
                    continue;

                var job = character.Jobs?.FirstOrDefault(entry => entry.Id == recipe.JobId);
                if (job == null)
                    continue;

                var experience = ResolveCraftJobExperience(contract.Rarity, (int)recipe.ResultLevel,
                    target.TargetCount, job.Level, job.LowerBoundExperience, job.UpperBoundExperience);
                if (experience <= 0)
                    continue;

                var previousLevel = job.Level;
                job.Experience += experience;
                totalGranted += experience;

                Logger.Info("[BountyCraftProgressionService] Character {0} completed craft bounty {1}: +{2} job XP on job {3} (recipe {4}, recipe level {5}, job level {6}->{7})",
                    character.Name, contract.Id, experience, job.Id, recipe.Id, recipe.ResultLevel, previousLevel, job.Level);
            }

            return totalGranted;
        }

        public static long ResolveCraftJobExperience(BountyRarity rarity, int recipeLevel, int craftedAmount,
            int jobLevel, long lowerBoundExperience, long upperBoundExperience)
        {
            if (recipeLevel <= 0 || craftedAmount <= 0 || jobLevel <= 0 || upperBoundExperience <= lowerBoundExperience)
                return 0;

            if (IsRecipeOutleveled(recipeLevel, jobLevel))
                return ResolveOutleveledCraftJobExperience(rarity, recipeLevel, craftedAmount, jobLevel);

            var levelSpan = upperBoundExperience - lowerBoundExperience;
            var amountMultiplier = ResolveCraftAmountMultiplier(craftedAmount);
            var reward = levelSpan * GetRelevantCraftSpanRatio(rarity) * amountMultiplier;

            return Math.Max(MinimumRelevantCraftJobExperience, (long)Math.Floor(reward));
        }

        public static double ResolveCraftJobLevelMultiplier(int recipeLevel, int jobLevel)
        {
            var safeRecipeLevel = Math.Max(1, recipeLevel);
            var safeJobLevel = Math.Max(1, jobLevel);
            var freeLevelCeiling = safeRecipeLevel + CraftJobProgressionGraceLevels;

            if (safeJobLevel <= freeLevelCeiling)
                return 1d;

            var ratio = (double)freeLevelCeiling / safeJobLevel;
            var multiplier = Math.Pow(ratio, OutleveledCraftPenaltyExponent);

            return Math.Max(MinimumOutleveledCraftMultiplier, Math.Min(1d, multiplier));
        }

        private static bool IsRecipeOutleveled(int recipeLevel, int jobLevel)
        {
            return jobLevel > recipeLevel + CraftJobProgressionGraceLevels;
        }

        private static long ResolveOutleveledCraftJobExperience(BountyRarity rarity, int recipeLevel, int craftedAmount, int jobLevel)
        {
            var baseReward = Math.Max(1, recipeLevel) * Math.Max(1, craftedAmount) * GetOutleveledCraftFlatMultiplier(rarity);
            var multiplier = ResolveCraftJobLevelMultiplier(recipeLevel, jobLevel);

            return Math.Max(1, (long)Math.Floor(baseReward * multiplier));
        }

        private static double ResolveCraftAmountMultiplier(int craftedAmount)
        {
            var amount = Math.Max(1, craftedAmount);
            return 1d + Math.Min(0.50d, Math.Log(amount, 2d) * 0.08d);
        }

        private static double GetRelevantCraftSpanRatio(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return 0.06d;
                case BountyRarity.Rare: return 0.10d;
                case BountyRarity.Epic: return 0.16d;
                case BountyRarity.Legendary: return 0.24d;
                default: return 0.06d;
            }
        }

        private static int GetOutleveledCraftFlatMultiplier(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return 6;
                case BountyRarity.Rare: return 10;
                case BountyRarity.Epic: return 16;
                case BountyRarity.Legendary: return 24;
                default: return 6;
            }
        }
    }
}

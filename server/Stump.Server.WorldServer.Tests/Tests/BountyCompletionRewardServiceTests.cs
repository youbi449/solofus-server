using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyCompletionRewardServiceTests
    {
        [Theory]
        [InlineData(BountyRarity.Common, 50, 1600UL)]
        [InlineData(BountyRarity.Rare, 50, 3000UL)]
        [InlineData(BountyRarity.Epic, 50, 6000UL)]
        [InlineData(BountyRarity.Legendary, 50, 11000UL)]
        [InlineData(BountyRarity.Legendary, 100, 19250UL)]
        public void ResolveKamasReward_ScalesByRarityAndZoneLevel(BountyRarity rarity, int zoneLevel, ulong expected)
        {
            var reward = BountyCompletionRewardService.ResolveKamasReward(rarity, zoneLevel);

            Assert.Equal(expected, reward);
        }

        [Theory]
        [InlineData(BountyRarity.Common, 47, 1615)]
        [InlineData(BountyRarity.Common, 50, 1715)]
        [InlineData(BountyRarity.Rare, 50, 3087)]
        [InlineData(BountyRarity.Epic, 50, 5832)]
        [InlineData(BountyRarity.Legendary, 100, 21043)]
        public void ResolveExperienceReward_ScalesByRarityAndZoneLevel(BountyRarity rarity, int zoneLevel, long expected)
        {
            var reward = BountyCompletionRewardService.ResolveExperienceReward(rarity, zoneLevel);

            Assert.Equal(expected, reward);
        }

        [Fact]
        public void ResolveExperienceReward_ClampsInvalidZoneLevels()
        {
            var reward = BountyCompletionRewardService.ResolveExperienceReward(BountyRarity.Common, -10);

            Assert.Equal(314, reward);
        }

        [Fact]
        public void ResolveExperienceReward_UsesSeparateCurveFromKamas()
        {
            var experience = BountyCompletionRewardService.ResolveExperienceReward(BountyRarity.Common, 47);
            var kamas = BountyCompletionRewardService.ResolveKamasReward(BountyRarity.Common, 47);

            Assert.NotEqual((long)kamas, experience);
        }

        [Theory]
        [InlineData(47, 8, 1.0)]
        [InlineData(47, 57, 1.0)]
        [InlineData(47, 200, 0.44)]
        [InlineData(1, 200, 0.15)]
        public void ResolveCharacterLevelRewardMultiplier_NerfsHighLevelLowZoneFarm(
            int zoneLevel, int characterLevel, double expectedRounded)
        {
            var multiplier = BountyCompletionRewardService.ResolveCharacterLevelRewardMultiplier(zoneLevel, characterLevel);

            Assert.Equal(expectedRounded, System.Math.Round(multiplier, 2));
        }

        [Fact]
        public void ResolveExperienceReward_WithCharacterLevel_KeepsOnLevelReward()
        {
            var rawReward = BountyCompletionRewardService.ResolveExperienceReward(BountyRarity.Common, 47);
            var adjustedReward = BountyCompletionRewardService.ResolveExperienceReward(BountyRarity.Common, 47, 8);

            Assert.Equal(rawReward, adjustedReward);
        }

        [Fact]
        public void ResolveExperienceReward_WithCharacterLevel_ReducesHighLevelLowZoneReward()
        {
            var reward = BountyCompletionRewardService.ResolveExperienceReward(BountyRarity.Common, 47, 200);

            Assert.Equal(714, reward);
        }

        [Fact]
        public void ResolveKamasReward_WithCharacterLevel_ReducesHighLevelLowZoneReward()
        {
            var reward = BountyCompletionRewardService.ResolveKamasReward(BountyRarity.Common, 47, 200);

            Assert.Equal(675UL, reward);
        }

        [Theory]
        [InlineData(BountyObjectiveType.DefeatMonsters, 1.0)]
        [InlineData(BountyObjectiveType.DefeatDungeon, 0.75)]
        [InlineData(BountyObjectiveType.CraftItems, 1.0)]
        [InlineData(BountyObjectiveType.PvpHunt, 1.0)]
        public void GetObjectiveCompletionRewardMultiplier_OnlyNormalizesSingleDungeonObjective(
            BountyObjectiveType objectiveType, double expected)
        {
            Assert.Equal(expected,
                BountyCompletionRewardService.GetObjectiveCompletionRewardMultiplier(objectiveType));
        }

        [Fact]
        public void ResolveCraftJobExperience_RelevantRecipeGrantsModestProgress()
        {
            var reward = BountyCraftProgressionService.ResolveCraftJobExperience(
                BountyRarity.Common,
                recipeLevel: 1,
                craftedAmount: 2,
                jobLevel: 1,
                lowerBoundExperience: 0,
                upperBoundExperience: 100);

            Assert.Equal(6, reward);
        }

        [Fact]
        public void ResolveCraftJobExperience_HighJobLowRecipeIgnoresLargeLevelSpan()
        {
            var reward = BountyCraftProgressionService.ResolveCraftJobExperience(
                BountyRarity.Common,
                recipeLevel: 1,
                craftedAmount: 4,
                jobLevel: 200,
                lowerBoundExperience: 1000000,
                upperBoundExperience: 2000000);

            Assert.Equal(1, reward);
        }

        [Fact]
        public void ResolveCraftJobLevelMultiplier_NerfsOutleveledRecipes()
        {
            var multiplier = BountyCraftProgressionService.ResolveCraftJobLevelMultiplier(
                recipeLevel: 1,
                jobLevel: 200);

            Assert.Equal(0.02, System.Math.Round(multiplier, 2));
        }
    }
}

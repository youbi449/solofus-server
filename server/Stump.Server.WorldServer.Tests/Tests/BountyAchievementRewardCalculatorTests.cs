using System;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyAchievementRewardCalculatorTests
    {
        [Fact]
        public void ResolveEffectiveLevel_ScalesWithBountyCountThreshold()
        {
            var earlyLevel = BountyAchievementRewardCalculator.ResolveEffectiveLevel(
                BountyAchievementConstants.GeneralCategoryId,
                5,
                1,
                new[] { "BC>0" });

            var lateLevel = BountyAchievementRewardCalculator.ResolveEffectiveLevel(
                BountyAchievementConstants.GeneralCategoryId,
                150,
                1,
                new[] { "BC>999" });

            Assert.True(earlyLevel >= 1);
            Assert.True(lateLevel > earlyLevel);
            Assert.Equal(200, lateLevel);
        }

        [Fact]
        public void ResolveEffectiveLevel_RarityAchievementsCarryMinimumLevel()
        {
            var commonLevel = BountyAchievementRewardCalculator.ResolveEffectiveLevel(
                BountyAchievementConstants.GeneralCategoryId,
                10,
                1,
                new[] { "BR>0,1" });

            var legendaryLevel = BountyAchievementRewardCalculator.ResolveEffectiveLevel(
                BountyAchievementConstants.GeneralCategoryId,
                30,
                1,
                new[] { "BR>0,3" });

            Assert.True(legendaryLevel > commonLevel);
            Assert.True(legendaryLevel >= 140);
        }

        [Fact]
        public void ResolveEffectiveLevel_UsesExplicitZoneLevelWhenProvided()
        {
            var level = BountyAchievementRewardCalculator.ResolveEffectiveLevel(
                BountyAchievementConstants.GetZoneCategoryId(18),
                5,
                87,
                new[] { "BA>0,18" });

            Assert.Equal(87, level);
        }

        [Fact]
        public void ResolveSizeScore_UsesMultipleObjectivesAndPoints()
        {
            var single = BountyAchievementRewardCalculator.ResolveSizeScore(
                10,
                new[] { "BT>9,0" });

            var meta = BountyAchievementRewardCalculator.ResolveSizeScore(
                150,
                new[] { "BT>99,0", "BT>99,1", "BT>99,3", "BT>19,2" });

            Assert.True(meta > single);
        }

        [Fact]
        public void ResolveExperienceReward_GivesOnlySmallAssistBelowPlayerLevel()
        {
            var reward = BountyAchievementRewardCalculator.ResolveExperienceReward(
                BountyAchievementConstants.GeneralCategoryId,
                20,
                1,
                new[] { "BR>0,2" },
                15);

            Assert.Equal(916, reward);
        }

        [Fact]
        public void ResolveExperienceReward_GivesOnlySmallAssistWhenPlayerReachedIt()
        {
            var reward = BountyAchievementRewardCalculator.ResolveExperienceReward(
                BountyAchievementConstants.GeneralCategoryId,
                20,
                1,
                new[] { "BR>0,2" },
                100);

            Assert.Equal(916, reward);
        }

        [Fact]
        public void ResolveExperienceReward_CapsLargeBountyAchievementAssist()
        {
            var reward = BountyAchievementRewardCalculator.ResolveExperienceReward(
                BountyAchievementConstants.GeneralCategoryId,
                150,
                1,
                new[] { "BT>99,0", "BT>99,1", "BT>99,3", "BT>19,2" },
                200);

            Assert.Equal(9070, reward);
        }
    }
}

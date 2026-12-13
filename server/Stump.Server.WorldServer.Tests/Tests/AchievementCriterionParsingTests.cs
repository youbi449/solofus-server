using System.Reflection;
using Stump.Server.WorldServer.Game.Achievements.Criterions;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Database.Achievements;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class AchievementCriterionParsingTests
    {
        [Theory]
        [InlineData("(EM>4051,0,d)&Wo=0", KillBossCriterion.Identifier)]
        [InlineData("(Ei>4051,7,d)&Wo=0", IdolsScoreCriterion.Identifier)]
        [InlineData("OA=116&SC=5&ST=2", AchievementCriterion.Identifier)]
        [InlineData("BC>999", BountyContractCountCriterion.Identifier)]
        [InlineData("BA>49,1", BountyContractAreaCriterion.Identifier)]
        [InlineData("BG>9,19,20,21,22,23,24", BountyContractRegionCriterion.Identifier)]
        [InlineData("BT>49,3", BountyContractTypeCriterion.Identifier)]
        [InlineData("BT>4,4,5,6", BountyContractTypeCriterion.Identifier)]
        [InlineData("BR>9,2", BountyContractRarityCriterion.Identifier)]
        [InlineData("BP>4,1", BountyReputationRankCriterion.Identifier)]
        public void ExtractKnownIdentifier_HandlesWrappedAndCompositeCriteria(string criterion, string expected)
        {
            var method = typeof(AbstractCriterion).GetMethod(
                "ExtractKnownIdentifier",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.NotNull(method);
            Assert.Equal(expected, method.Invoke(null, new object[] { criterion }));
        }

        [Theory]
        [InlineData("COMMON", 0)]
        [InlineData("RARE", 1)]
        [InlineData("EPIC", 2)]
        [InlineData("LEGENDARY", 3)]
        [InlineData("unknown", 0)]
        public void BountyRarityRank_MapsKnownRarities(string rarity, int expected)
        {
            Assert.Equal(expected, BountyContractCompletionService.GetRarityRank(rarity));
        }

        [Fact]
        public void BountyRegionCriterion_ParsesThresholdAndGroupedAreas()
        {
            var criterion = new BountyContractRegionCriterion(new AchievementObjectiveRecord
            {
                Criterion = "BG>39,19,20,21,22,23,24"
            });

            Assert.Equal(39, criterion.Threshold);
            Assert.Equal(new[] { 19, 20, 21, 22, 23, 24 }, criterion.AreaIds);
            Assert.Equal((ushort)40, criterion.MaxValue);
        }

        [Fact]
        public void BountyTypeCriterion_ParsesMultipleWarObjectiveTypes()
        {
            var criterion = new BountyContractTypeCriterion(new AchievementObjectiveRecord
            {
                Criterion = "BT>4,4,5,6"
            });

            Assert.Equal(4, criterion.Threshold);
            Assert.Equal(new[] { 4, 5, 6 }, criterion.ObjectiveTypes);
            Assert.Equal((ushort)5, criterion.MaxValue);
        }
    }
}

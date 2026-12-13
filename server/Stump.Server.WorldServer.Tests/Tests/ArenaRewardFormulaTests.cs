using Stump.Server.WorldServer.Game.Arena;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class ArenaRewardFormulaTests
    {
        [Fact]
        public void ComputeWinExperience_Level20_UsesThirtyPercentOfCurrentLevelSpan()
        {
            var reward = ArenaRankFormulas.ComputeWinExperience(
                level: 20,
                lowerBoundExperience: 171000,
                upperBoundExperience: 202000,
                arenaMode: 3);

            Assert.Equal(9300, reward);
        }

        [Theory]
        [InlineData(50, 5350000, 5860000, 153000)]
        [InlineData(100, 95886000, 99823000, 1181100)]
        [InlineData(150, 534476000, 550933000, 3291400)]
        [InlineData(190, 2054975000, 2192686000, 1377110)]
        [InlineData(199, 3703616000, 5555424000, 18518080)]
        public void ComputeWinExperience_UsesRequestedLevelBands(
            ushort level,
            long lowerBoundExperience,
            long upperBoundExperience,
            int expected)
        {
            var reward = ArenaRankFormulas.ComputeWinExperience(
                level,
                lowerBoundExperience,
                upperBoundExperience,
                arenaMode: 3);

            Assert.Equal(expected, reward);
        }

        [Fact]
        public void ComputeWinExperience_OneVsOneGivesHalfTeamModeExperience()
        {
            var teamReward = ArenaRankFormulas.ComputeWinExperience(
                level: 150,
                lowerBoundExperience: 534476000,
                upperBoundExperience: 550933000,
                arenaMode: 3);
            var oneVsOneReward = ArenaRankFormulas.ComputeWinExperience(
                level: 150,
                lowerBoundExperience: 534476000,
                upperBoundExperience: 550933000,
                arenaMode: 1);

            Assert.Equal(3291400, teamReward);
            Assert.Equal(1645700, oneVsOneReward);
        }

        [Fact]
        public void ComputeWinExperience_Level101_UsesTwentyPercentBand()
        {
            var reward = ArenaRankFormulas.ComputeWinExperience(
                level: 101,
                lowerBoundExperience: 99823000,
                upperBoundExperience: 103885000,
                arenaMode: 3);

            Assert.Equal(812400, reward);
        }

        [Fact]
        public void ComputeWinExperience_Level200_DoesNotGrantExperience()
        {
            var reward = ArenaRankFormulas.ComputeWinExperience(
                level: 200,
                lowerBoundExperience: 5555424000,
                upperBoundExperience: long.MaxValue,
                arenaMode: 3);

            Assert.Equal(0, reward);
        }
    }
}

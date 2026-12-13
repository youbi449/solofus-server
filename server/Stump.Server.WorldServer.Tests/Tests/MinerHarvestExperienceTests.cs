using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Jobs;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class MinerHarvestExperienceTests
    {
        [Theory]
        [InlineData(1, 8)]
        [InlineData(5, 8)]
        [InlineData(6, 7)]
        [InlineData(10, 7)]
        [InlineData(11, 6)]
        [InlineData(15, 6)]
        [InlineData(16, 6)]
        [InlineData(20, 6)]
        [InlineData(21, 5)]
        public void Miner_UsesTheConfiguredEarlyLevelHarvestBonus(int jobLevel, int expectedXp)
        {
            var xp = new JobManager().GetHarvestJobXp((int)JobEnum.MINEUR, 1, jobLevel);

            Assert.Equal(expectedXp, xp);
        }

        [Fact]
        public void OtherJobs_KeepTheNormalHarvestExperience()
        {
            var xp = new JobManager().GetHarvestJobXp((int)JobEnum.PAYSAN, 1, 1);

            Assert.Equal(5, xp);
        }
    }
}

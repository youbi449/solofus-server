using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyWarAccessTests
    {
        [Theory]
        [InlineData(19, 1, false)]
        [InlineData(20, 1, true)]
        [InlineData(200, 1, true)]
        [InlineData(20, BountySlotManager.INCARNAM_AREA_ID, false)]
        [InlineData(19, BountySlotManager.INCARNAM_AREA_ID, false)]
        public void CanAccessWarBounties_RequiresLevel20AndNotIncarnam(int level, int areaId, bool expected)
        {
            Assert.Equal(expected, BountySlotManager.CanAccessWarBounties(level, areaId));
        }
    }
}

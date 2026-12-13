using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Fights;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class PortalExitValidationTests
    {
        [Fact]
        public void PortalExitMustBeWalkableDuringFight()
        {
            var walkable = new Cell(9) { Id = 1, LosMov = 0 };
            var decor = new Cell(9) { Id = 2, LosMov = 1 };
            var blockedDuringFight = new Cell(9) { Id = 3, LosMov = 2 };

            Assert.True(FightPortalsManager.IsValidPortalExitCell(walkable));
            Assert.False(FightPortalsManager.IsValidPortalExitCell(decor));
            Assert.False(FightPortalsManager.IsValidPortalExitCell(blockedDuringFight));
            Assert.False(FightPortalsManager.IsValidPortalExitCell(null));
        }

        [Fact]
        public void BlockedProjectionCannotBeUsedAsAPortalCast()
        {
            var projection = FightPortalsManager.PortalProjection.BlockedExit(
                new Cell(9) { Id = 10 },
                new Cell(9) { Id = 11 },
                new short[] { 10, 11 });

            Assert.True(projection.IsBlockedExit);
            Assert.False(projection.IsCastedInPortal);
            Assert.Null(projection.TargetedCell);
        }
    }
}

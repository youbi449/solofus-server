using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Fights.Placement;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class FightPlacementCellAllocatorTests
    {
        [Fact]
        public void GetUniqueAvailableCells_RemovesDuplicatesAndOccupiedCells()
        {
            var first = new Cell(9) { Id = 12 };
            var duplicate = new Cell(9) { Id = 12 };
            var occupied = new Cell(9) { Id = 14 };
            var free = new Cell(9) { Id = 18 };

            var result = FightPlacementCellAllocator.GetUniqueAvailableCells(
                new[] { first, duplicate, occupied, free },
                new HashSet<int> { 14 });

            Assert.Equal(new short[] { 12, 18 }, result.Select(cell => cell.Id).ToArray());
            Assert.Same(first, result[0]);
        }
    }
}

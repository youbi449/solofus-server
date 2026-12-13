using System;
using System.Linq;
using Stump.Core.IO;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class PathfinderMovementTests
    {
        [Fact]
        public void FindPathWithinMovementPoints_StopsAtTheMovementLimit()
        {
            var map = CreateOpenMap();
            var pathfinder = new Pathfinder(map.CellsInfoProvider);

            var path = pathfinder.FindPathWithinMovementPoints(0, new MapPoint(5, 0).CellId, false, 4);

            Assert.True(path.IsEmpty());
        }

        [Fact]
        public void FindPathWithinMovementPoints_ReturnsAPathInsideTheLimit()
        {
            var map = CreateOpenMap();
            var pathfinder = new Pathfinder(map.CellsInfoProvider);

            var path = pathfinder.FindPathWithinMovementPoints(0, new MapPoint(4, 0).CellId, false, 4);

            Assert.False(path.IsEmpty());
            Assert.Equal(4, path.MPCost);
            Assert.Equal(new MapPoint(4, 0).CellId, path.EndCell.Id);
        }

        private static Map CreateOpenMap()
        {
            var cells = Enumerable.Range(0, (int)MapPoint.MapSize)
                .Select(id => new Cell(9)
                {
                    Id = (short)id,
                    LosMov = 0,
                    MapChangeData = 0,
                })
                .ToArray();

            var rawCells = new byte[cells.Length * Cell.StructSize];
            for (var i = 0; i < cells.Length; i++)
                Array.Copy(cells[i].Serialize(), 0, rawCells, i * Cell.StructSize, Cell.StructSize);

            var record = new MapRecord
            {
                Id = 1,
                Version = 9,
                TopNeighbourId = -1,
                BottomNeighbourId = -1,
                LeftNeighbourId = -1,
                RightNeighbourId = -1,
                ClientTopNeighbourId = -1,
                ClientBottomNeighbourId = -1,
                ClientLeftNeighbourId = -1,
                ClientRightNeighbourId = -1,
                CompressedCells = ZipHelper.Compress(rawCells),
            };

            return new Map(record);
        }
    }
}

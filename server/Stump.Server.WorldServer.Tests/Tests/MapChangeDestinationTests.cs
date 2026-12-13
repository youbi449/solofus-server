using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Stump.Core.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class MapChangeDestinationTests
    {
        public static IEnumerable<object[]> ExitDirections()
        {
            yield return new object[] { MapNeighbour.Left, MapNeighbour.Right };
            yield return new object[] { MapNeighbour.Right, MapNeighbour.Left };
            yield return new object[] { MapNeighbour.Top, MapNeighbour.Bottom };
            yield return new object[] { MapNeighbour.Bottom, MapNeighbour.Top };
        }

        [Theory]
        [MemberData(nameof(ExitDirections))]
        public void BlockedArrival_FallbackUsesOppositeVisualBorder(
            MapNeighbour exitDirection,
            MapNeighbour expectedEntryBorder)
        {
            var method = typeof(RolePlayActor).GetMethod(
                "GetFallbackBorder",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.NotNull(method);

            var fallbackBorder = (MapNeighbour)method.Invoke(null, new object[] { exitDirection });
            var fallbackCells = MapPoint.GetBorderCells(fallbackBorder).ToArray();

            Assert.NotEmpty(fallbackCells);
            Assert.All(fallbackCells, point => Assert.True(
                point.IsOnMapBorder(expectedEntryBorder),
                $"Exit {exitDirection} selected cell {point.CellId} outside {expectedEntryBorder} border."));
        }

        [Fact]
        public void ScrollDestination_FallsBackToInteriorCellWhenBorderIsBlocked()
        {
            var method = typeof(RolePlayActor).GetMethod(
                "ResolveScrollMapDestinationCell",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.NotNull(method);

            var map = CreateInteriorMap();
            var destination = (Cell)method.Invoke(
                null,
                new object[] { map, (short)98, MapNeighbour.Right });

            Assert.NotNull(destination);
            Assert.True(map.IsCellWalkable(destination));
            Assert.NotEqual(98, destination.Id);
            Assert.DoesNotContain(
                destination.Id,
                MapPoint.GetBorderCells(MapNeighbour.Right).Select(point => point.CellId));
        }

        private static Map CreateInteriorMap()
        {
            var cells = Enumerable.Range(0, (int)MapPoint.MapSize)
                .Select(id => new Cell(9)
                {
                    Id = (short)id,
                    LosMov = (byte)(id >= 160 && id <= 220 && id % 28 != 0 ? 0 : 1),
                    MapChangeData = 0,
                })
                .ToArray();

            var rawCells = new byte[cells.Length * Cell.StructSize];
            for (var i = 0; i < cells.Length; i++)
                System.Array.Copy(cells[i].Serialize(), 0, rawCells, i * Cell.StructSize, Cell.StructSize);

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

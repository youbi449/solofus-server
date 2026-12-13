using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.IO;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// In-memory maps for placement tests. Version 9 makes LosMov 1 mean "not walkable",
    /// so a cell is usable unless it is listed as blocked.
    /// </summary>
    internal static class FightPlacementTestMaps
    {
        public static Map Create(params int[] blockedCellIds)
        {
            return CreateWith(blockedCellIds ?? new int[0], null);
        }

        /// <summary>Opens only the listed cells; every other cell is a wall.</summary>
        public static Map CreateOpenOnly(params int[] openCellIds)
        {
            return CreateWith(null, openCellIds ?? new int[0]);
        }

        private static Map CreateWith(IEnumerable<int> blockedCellIds, IEnumerable<int> openCellIds)
        {
            var blocked = blockedCellIds == null ? null : new HashSet<int>(blockedCellIds);
            var open = openCellIds == null ? null : new HashSet<int>(openCellIds);

            var cells = Enumerable.Range(0, (int)MapPoint.MapSize)
                .Select(id =>
                {
                    var usable = blocked != null ? !blocked.Contains(id) : open.Contains(id);
                    return new Cell(9)
                    {
                        Id = (short)id,
                        LosMov = usable ? (byte)0 : (byte)1,
                        MapChangeData = 0,
                    };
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

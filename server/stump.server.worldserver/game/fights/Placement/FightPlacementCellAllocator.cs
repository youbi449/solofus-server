using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.Game.Fights.Placement
{
    public static class FightPlacementCellAllocator
    {
        public static Cell[] GetUniqueAvailableCells(IEnumerable<Cell> cells, IEnumerable<int> occupiedCellIds)
        {
            var occupied = new HashSet<int>(occupiedCellIds ?? Enumerable.Empty<int>());

            return (cells ?? Enumerable.Empty<Cell>())
                .Where(cell => cell != null && !occupied.Contains(cell.Id))
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .ToArray();
        }
    }
}

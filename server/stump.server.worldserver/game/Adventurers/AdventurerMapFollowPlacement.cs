using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Pure map-follow placement for recruited adventurers (crown while moving, battalion when idle).
    /// </summary>
    public static class AdventurerMapFollowPlacement
    {
        private static readonly DirectionsEnum[] CrownRingDirections =
        {
            DirectionsEnum.DIRECTION_EAST,
            DirectionsEnum.DIRECTION_SOUTH_EAST,
            DirectionsEnum.DIRECTION_SOUTH,
            DirectionsEnum.DIRECTION_SOUTH_WEST,
            DirectionsEnum.DIRECTION_WEST,
            DirectionsEnum.DIRECTION_NORTH_WEST,
            DirectionsEnum.DIRECTION_NORTH,
            DirectionsEnum.DIRECTION_NORTH_EAST
        };

        public static short? ResolveCrownCell(
            short ownerDestinationCellId,
            int adventurerIndex,
            Func<short, bool> isAvailable,
            ISet<short> reserved)
        {
            if (isAvailable == null)
                throw new ArgumentNullException(nameof(isAvailable));
            if (reserved == null)
                throw new ArgumentNullException(nameof(reserved));
            if (adventurerIndex < 0)
                return null;

            var owner = new MapPoint(ownerDestinationCellId);
            var preferred = EnumerateCrownCandidates(owner)
                .Where(id => id != ownerDestinationCellId && isAvailable(id))
                .Distinct()
                .OrderBy(id => id)
                .ToList();

            var remaining = preferred.Where(id => !reserved.Contains(id)).ToList();
            if (remaining.Count == 0)
                return null;

            short chosen;
            if (adventurerIndex < preferred.Count && !reserved.Contains(preferred[adventurerIndex]))
                chosen = preferred[adventurerIndex];
            else
                chosen = remaining[0];

            reserved.Add(chosen);
            return chosen;
        }

        public static short? ResolveBattalionCell(
            short ownerCellId,
            DirectionsEnum ownerDirection,
            int adventurerIndex,
            Func<short, bool> isAvailable,
            ISet<short> reserved)
        {
            if (isAvailable == null)
                throw new ArgumentNullException(nameof(isAvailable));
            if (reserved == null)
                throw new ArgumentNullException(nameof(reserved));
            if (adventurerIndex < 0)
                return null;

            var owner = new MapPoint(ownerCellId);
            var left = RotateLeft90(ownerDirection);
            var right = RotateRight90(ownerDirection);
            var side = (adventurerIndex % 2) == 0 ? left : right;
            var rank = (adventurerIndex / 2) + 1;

            var intended = owner.GetCellInDirection(side, rank);
            if (intended != null)
            {
                var intendedId = intended.CellId;
                if (intendedId != ownerCellId && isAvailable(intendedId) && !reserved.Contains(intendedId))
                {
                    reserved.Add(intendedId);
                    return intendedId;
                }
            }

            var fallbackOrigin = intended ?? owner;
            var fallback = FindNearestAvailable(fallbackOrigin, ownerCellId, side, isAvailable, reserved);
            if (fallback.HasValue)
                reserved.Add(fallback.Value);

            return fallback;
        }

        public static DirectionsEnum RotateLeft90(DirectionsEnum direction)
        {
            return (DirectionsEnum)(((int)direction + 6) % 8);
        }

        public static DirectionsEnum RotateRight90(DirectionsEnum direction)
        {
            return (DirectionsEnum)(((int)direction + 2) % 8);
        }

        private static IEnumerable<short> EnumerateCrownCandidates(MapPoint owner)
        {
            for (var distance = 1; distance <= 2; distance++)
            {
                foreach (var direction in CrownRingDirections)
                {
                    var point = owner.GetCellInDirection(direction, distance);
                    if (point != null)
                        yield return point.CellId;
                }
            }
        }

        private static short? FindNearestAvailable(
            MapPoint origin,
            short ownerCellId,
            DirectionsEnum preferredSide,
            Func<short, bool> isAvailable,
            ISet<short> reserved)
        {
            // Prefer extending further on the same side of the line, then ring search.
            for (var step = 1; step <= 6; step++)
            {
                var along = origin.GetCellInDirection(preferredSide, step);
                if (along != null)
                {
                    var id = along.CellId;
                    if (id != ownerCellId && isAvailable(id) && !reserved.Contains(id))
                        return id;
                }
            }

            var visited = new HashSet<short> { ownerCellId };
            var queue = new Queue<MapPoint>();
            queue.Enqueue(origin);
            visited.Add(origin.CellId);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var direction in CrownRingDirections)
                {
                    var next = current.GetNearestCellInDirection(direction);
                    if (next == null || !visited.Add(next.CellId))
                        continue;

                    var id = next.CellId;
                    if (id != ownerCellId && isAvailable(id) && !reserved.Contains(id))
                        return id;

                    queue.Enqueue(next);
                }
            }

            return null;
        }
    }
}

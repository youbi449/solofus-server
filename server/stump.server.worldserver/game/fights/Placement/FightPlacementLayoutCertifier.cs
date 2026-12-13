using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Fights.Placement
{
    /// <summary>
    /// Verdict for a pair of fight start zones: whether a real fight can be hosted on it,
    /// the measured engagement distance and the first blocking reason.
    /// </summary>
    public sealed class FightPlacementCertification
    {
        private FightPlacementCertification(bool isCertified, int blueCount, int redCount, int engagementDistance, string failure)
        {
            IsCertified = isCertified;
            BlueCount = blueCount;
            RedCount = redCount;
            EngagementDistance = engagementDistance;
            Failure = failure;
        }

        public bool IsCertified { get; private set; }

        public int BlueCount { get; private set; }

        public int RedCount { get; private set; }

        /// <summary>
        /// Movement cells between the closest blue and the closest red start cell (-1 when unknown).
        /// </summary>
        public int EngagementDistance { get; private set; }

        /// <summary>
        /// First blocking reason, null when the layout is certified.
        /// </summary>
        public string Failure { get; private set; }

        public static FightPlacementCertification Certified(int blueCount, int redCount, int engagementDistance)
        {
            return new FightPlacementCertification(true, blueCount, redCount, engagementDistance, null);
        }

        public static FightPlacementCertification Rejected(string failure, int blueCount = 0, int redCount = 0,
            int engagementDistance = -1)
        {
            return new FightPlacementCertification(false, blueCount, redCount, engagementDistance, failure);
        }
    }

    /// <summary>
    /// Certifies that two start zones can host a real fight: enough cells per team, every cell
    /// walkable during the fight and free of interactive objects, both zones inside one reachable
    /// area, and the zones close enough that the teams can actually engage each other.
    /// This is the single gate used for authored layouts, generated layouts and the admin command.
    /// </summary>
    public static class FightPlacementLayoutCertifier
    {
        public const int MinimumCellsPerTeam = 8;

        /// <summary>
        /// Upper bound of the movement distance between both zones. Authored layouts of the live
        /// database reach 24 movement cells, so the bound allows that; anything farther is a gap
        /// the teams cannot reliably close.
        /// </summary>
        public const int MaximumEngagementDistance = 24;

        public static FightPlacementCertification Certify(Map map, IEnumerable<short> blueCellIds, IEnumerable<short> redCellIds)
        {
            return Certify(map, blueCellIds, redCellIds, MinimumCellsPerTeam, MaximumEngagementDistance);
        }

        public static FightPlacementCertification Certify(Map map, IEnumerable<short> blueCellIds, IEnumerable<short> redCellIds,
            int minimumCellsPerTeam, int maximumEngagementDistance)
        {
            if (map == null)
                return FightPlacementCertification.Rejected("map is null");
            if (map.Cells == null || map.Cells.Length == 0)
                return FightPlacementCertification.Rejected("map has no cells");

            var blueIds = Materialize(blueCellIds);
            var redIds = Materialize(redCellIds);

            if (blueIds.Length != blueIds.Distinct().Count())
                return FightPlacementCertification.Rejected("blue zone repeats the same cell twice", blueIds.Length, redIds.Length);
            if (redIds.Length != redIds.Distinct().Count())
                return FightPlacementCertification.Rejected("red zone repeats the same cell twice", blueIds.Length, redIds.Length);
            if (blueIds.Intersect(redIds).Any())
                return FightPlacementCertification.Rejected("blue and red zones share a cell", blueIds.Length, redIds.Length);
            if (blueIds.Length < minimumCellsPerTeam || redIds.Length < minimumCellsPerTeam)
            {
                return FightPlacementCertification.Rejected(
                    string.Format("only {0} blue / {1} red cells, at least {2} per team required",
                        blueIds.Length, redIds.Length, minimumCellsPerTeam),
                    blueIds.Length, redIds.Length);
            }

            var usableCells = BuildUsableCellMask(map, out var interactiveCellIds);

            if (!AreUsable(blueIds, usableCells, interactiveCellIds, out var invalidBlue))
                return FightPlacementCertification.Rejected(invalidBlue, blueIds.Length, redIds.Length);
            if (!AreUsable(redIds, usableCells, interactiveCellIds, out var invalidRed))
                return FightPlacementCertification.Rejected(invalidRed, blueIds.Length, redIds.Length);

            var distances = ComputeDistances(map, usableCells, blueIds);

            var unreachable = FindUnreachable(blueIds.Concat(redIds), distances);
            if (unreachable.HasValue)
            {
                return FightPlacementCertification.Rejected(
                    string.Format("cell {0} cannot be reached on foot from the blue zone", unreachable.Value),
                    blueIds.Length, redIds.Length);
            }

            var engagementDistance = redIds.Min(id => distances[id]);
            if (engagementDistance > maximumEngagementDistance)
            {
                return FightPlacementCertification.Rejected(
                    string.Format("zones are {0} movement cells apart, at most {1} allowed",
                        engagementDistance, maximumEngagementDistance),
                    blueIds.Length, redIds.Length, engagementDistance);
            }

            return FightPlacementCertification.Certified(blueIds.Length, redIds.Length, engagementDistance);
        }

        /// <summary>
        /// Cells a fighter can stand on when the fight starts. Mirrors the placement filter used
        /// when a map builds its own placement: walkable during the fight, no farm cell, no
        /// role-play only wall and no interactive object.
        /// </summary>
        internal static bool IsFightPlacementCell(Map map, Cell cell, ISet<int> interactiveCellIds)
        {
            return cell != null &&
                   cell.Id >= 0 &&
                   cell.Id < map.Cells.Length &&
                   cell.Walkable &&
                   !cell.FarmCell &&
                   !cell.NonWalkableDuringFight &&
                   !cell.NonWalkableDuringRP &&
                   !interactiveCellIds.Contains(cell.Id);
        }

        internal static bool[] BuildUsableCellMask(Map map, out HashSet<int> interactiveCellIds)
        {
            var interactives = new HashSet<int>(map.GetInteractiveObjects()
                .Where(interactive => interactive != null && interactive.Cell != null)
                .Select(interactive => (int)interactive.Cell.Id));
            interactiveCellIds = interactives;

            var mask = new bool[map.Cells.Length];
            for (var id = 0; id < map.Cells.Length; id++)
                mask[id] = IsFightPlacementCell(map, map.Cells[id], interactives);

            return mask;
        }

        /// <summary>
        /// Movement distances (in cells) from the given sources, walking only through usable cells.
        /// Unreachable cells keep -1. Fight movement is orthogonal, so only the four cell
        /// neighbours are followed.
        /// </summary>
        internal static int[] ComputeDistances(Map map, bool[] usableCells, IEnumerable<short> sources)
        {
            var distances = new int[map.Cells.Length];
            for (var i = 0; i < distances.Length; i++)
                distances[i] = -1;

            var queue = new Queue<short>();
            foreach (var source in sources)
            {
                if (source < 0 || source >= usableCells.Length || !usableCells[source] || distances[source] == 0)
                    continue;

                distances[source] = 0;
                queue.Enqueue(source);
            }

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var adjacent in new MapPoint(current).GetAdjacentCells())
                {
                    var id = adjacent.CellId;
                    if (id < 0 || id >= usableCells.Length || !usableCells[id] || distances[id] >= 0)
                        continue;

                    distances[id] = distances[current] + 1;
                    queue.Enqueue(id);
                }
            }

            return distances;
        }

        private static bool AreUsable(IEnumerable<short> cellIds, bool[] usableCells, ISet<int> interactiveCellIds, out string failure)
        {
            foreach (var id in cellIds)
            {
                if (id < 0 || id >= usableCells.Length)
                {
                    failure = string.Format("cell {0} does not exist on the map", id);
                    return false;
                }

                if (!usableCells[id])
                {
                    failure = interactiveCellIds.Contains(id)
                        ? string.Format("cell {0} holds an interactive object", id)
                        : string.Format("cell {0} is not walkable during a fight", id);
                    return false;
                }
            }

            failure = null;
            return true;
        }

        private static int? FindUnreachable(IEnumerable<short> cellIds, int[] distances)
        {
            foreach (var id in cellIds)
            {
                if (id < 0 || id >= distances.Length || distances[id] < 0)
                    return id;
            }

            return null;
        }

        private static short[] Materialize(IEnumerable<short> cellIds)
        {
            return cellIds == null ? new short[0] : cellIds.ToArray();
        }
    }
}

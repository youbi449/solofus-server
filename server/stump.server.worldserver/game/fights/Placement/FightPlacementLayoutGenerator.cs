using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Fights.Placement
{
    /// <summary>
    /// How far the two camps start from each other. A map offers several of them so consecutive
    /// fights do not all open at the same range.
    /// </summary>
    public enum FightPlacementEngagementProfile
    {
        Melee,
        Mid,
        Long,
        Flank,
    }

    /// <summary>
    /// Engagement distance band a generated layout must land in, in movement cells between the
    /// closest blue and the closest red start cell.
    /// </summary>
    public sealed class FightPlacementEngagementTarget
    {
        public FightPlacementEngagementTarget(FightPlacementEngagementProfile profile, int minimumDistance, int maximumDistance,
            int minimumLateralSeparation = 0)
        {
            Profile = profile;
            MinimumDistance = minimumDistance;
            MaximumDistance = maximumDistance;
            MinimumLateralSeparation = minimumLateralSeparation;
        }

        public FightPlacementEngagementProfile Profile { get; private set; }

        public int MinimumDistance { get; private set; }

        public int MaximumDistance { get; private set; }

        /// <summary>
        /// Minimum separation on both map axes for non face-to-face layouts. Zero keeps the
        /// ordinary distance-only behavior used by melee, mid and long profiles.
        /// </summary>
        public int MinimumLateralSeparation { get; private set; }

        public override string ToString()
        {
            return string.Format("{0} {1}-{2}", Profile, MinimumDistance, MaximumDistance);
        }
    }

    /// <summary>
    /// Layout built by the generator: both zones plus the engagement distance they actually reach,
    /// so the caller can keep one layout per range instead of a pile of identical openings.
    /// </summary>
    public sealed class FightPlacementCandidate
    {
        public FightPlacementCandidate(FightPlacementEngagementProfile profile, Cell[] blueCells, Cell[] redCells, int engagementDistance)
        {
            Profile = profile;
            BlueCells = blueCells;
            RedCells = redCells;
            EngagementDistance = engagementDistance;
        }

        public FightPlacementEngagementProfile Profile { get; private set; }

        public Cell[] BlueCells { get; private set; }

        public Cell[] RedCells { get; private set; }

        public int EngagementDistance { get; private set; }
    }

    /// <summary>
    /// Builds fight placement layouts from the map itself when no authored layout is available.
    /// Each candidate is two compact camps grown on the walkable area, separated by the distance
    /// asked for by the target, and it is only returned once the certifier accepts it.
    /// </summary>
    public static class FightPlacementLayoutGenerator
    {
        public const int MaximumAttempts = 32;

        /// <summary>
        /// Hard ceiling for a generated gap, aligned with the certifier bound: the authored
        /// placements of the live database already open fights up to that distance.
        /// </summary>
        public const int MaximumGeneratedEngagementDistance = FightPlacementLayoutCertifier.MaximumEngagementDistance;

        /// <summary>
        /// Bands offered for one map, scaled by how far apart two points of its walkable area can
        /// be: contact, half the map, then most of the map.
        /// </summary>
        public static FightPlacementEngagementTarget[] BuildTargets(Map map)
        {
            if (map == null)
                throw new ArgumentNullException("map");

            var span = MeasureWalkableSpan(map);
            if (span <= 0)
                return new FightPlacementEngagementTarget[0];

            var reachableSpan = Math.Min(span, MaximumGeneratedEngagementDistance);
            var targets = new List<FightPlacementEngagementTarget>();
            AddTarget(targets, FightPlacementEngagementProfile.Melee, 1, 2, reachableSpan);

            var midLow = Math.Max(3, reachableSpan / 3);
            var midHigh = Math.Min(reachableSpan, Math.Max(midLow, (reachableSpan * 2) / 3));
            AddTarget(targets, FightPlacementEngagementProfile.Mid, midLow, midHigh, reachableSpan);

            var longLow = Math.Max(midHigh + 1, (reachableSpan * 3) / 4);
            AddTarget(targets, FightPlacementEngagementProfile.Long, longLow, reachableSpan, reachableSpan);

            // A flank needs enough room to move sideways as well as forward. Small and narrow
            // maps stay on the three readable distance profiles instead of forcing a fake flank.
            if (span >= 24)
            {
                var flankLow = Math.Max(midLow, reachableSpan / 2);
                AddTarget(targets, FightPlacementEngagementProfile.Flank, flankLow, reachableSpan, reachableSpan,
                    Math.Max(2, reachableSpan / 8));
            }

            return targets.ToArray();
        }

        public static FightPlacementCandidate TryGenerate(Map map, int cellsPerTeam, Random random,
            FightPlacementEngagementTarget target, out string failure)
        {
            if (map == null)
            {
                failure = "map is null";
                return null;
            }

            if (target == null)
            {
                failure = "target is null";
                return null;
            }

            var perTeam = Math.Max(cellsPerTeam, FightPlacementLayoutCertifier.MinimumCellsPerTeam);
            var usableMask = FightPlacementLayoutCertifier.BuildUsableCellMask(map, out _);
            var walkable = LargestWalkableZone(map, usableMask);
            if (walkable.Count < perTeam * 2)
            {
                failure = string.Format("map only has {0} walkable cells in one zone, {1} needed", walkable.Count, perTeam * 2);
                return null;
            }

            failure = "no candidate produced";
            for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                var firstAnchor = walkable[random.Next(walkable.Count)];
                var blueIds = GrowCamp(walkable, firstAnchor, perTeam, null);
                if (blueIds.Length < perTeam)
                {
                    failure = string.Format("only {0} cells around the first camp", blueIds.Length);
                    continue;
                }

                var distancesFromBlue = FightPlacementLayoutCertifier.ComputeDistances(map, usableMask, blueIds);
                var secondAnchors = walkable
                    .Where(cell => distancesFromBlue[cell] >= target.MinimumDistance &&
                                   distancesFromBlue[cell] <= target.MaximumDistance &&
                                   HasLateralSeparation(firstAnchor, cell, target.MinimumLateralSeparation))
                    .ToArray();
                if (secondAnchors.Length == 0)
                {
                    failure = string.Format("no walkable cell sits {0}-{1} movement cells from the first camp",
                        target.MinimumDistance, target.MaximumDistance);
                    continue;
                }

                var secondAnchor = secondAnchors[random.Next(secondAnchors.Length)];
                var redIds = GrowCamp(walkable, secondAnchor, perTeam,
                    cell => distancesFromBlue[cell] >= target.MinimumDistance &&
                            HasLateralSeparation(firstAnchor, cell, target.MinimumLateralSeparation));
                if (redIds.Length < perTeam)
                {
                    failure = string.Format("only {0} cells around the second camp at distance {1}",
                        redIds.Length, distancesFromBlue[secondAnchor]);
                    continue;
                }

                var certification = FightPlacementLayoutCertifier.Certify(map, blueIds, redIds, perTeam,
                    FightPlacementLayoutCertifier.MaximumEngagementDistance);
                if (!certification.IsCertified)
                {
                    failure = certification.Failure;
                    continue;
                }

                if (certification.EngagementDistance < target.MinimumDistance ||
                    certification.EngagementDistance > target.MaximumDistance)
                {
                    failure = string.Format("camps ended {0} movement cells apart instead of {1}-{2}",
                        certification.EngagementDistance, target.MinimumDistance, target.MaximumDistance);
                    continue;
                }

                return new FightPlacementCandidate(target.Profile, ToCells(map, blueIds), ToCells(map, redIds),
                    certification.EngagementDistance);
            }

            return null;
        }

        /// <summary>
        /// Largest set of walkable cells a fighter can move through. Camps are always grown inside
        /// it, so a layout can never end up split across two broken areas.
        /// </summary>
        private static List<short> LargestWalkableZone(Map map, bool[] usableMask)
        {
            var largest = new List<short>();
            var visited = new bool[usableMask.Length];
            var queue = new Queue<short>();

            for (var id = 0; id < usableMask.Length; id++)
            {
                if (!usableMask[id] || visited[id])
                    continue;

                var zone = new List<short>();
                visited[id] = true;
                queue.Enqueue((short)id);

                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    zone.Add(current);

                    foreach (var adjacent in new MapPoint(current).GetAdjacentCells())
                    {
                        var next = adjacent.CellId;
                        if (next < 0 || next >= usableMask.Length || !usableMask[next] || visited[next])
                            continue;

                        visited[next] = true;
                        queue.Enqueue(next);
                    }
                }

                if (zone.Count > largest.Count)
                    largest = zone;
            }

            return largest;
        }

        /// <summary>
        /// Grows a compact camp of start cells around an anchor, staying inside the walkable area
        /// and inside the optional restriction (used to keep the second camp at its distance).
        /// </summary>
        private static short[] GrowCamp(List<short> walkable, short anchor, int needed, Func<short, bool> allowed)
        {
            var inside = new HashSet<short>(walkable);
            var collected = new List<short>(needed);
            var visited = new HashSet<short> { anchor };
            var queue = new Queue<short>();
            queue.Enqueue(anchor);

            while (queue.Count > 0 && collected.Count < needed)
            {
                var current = queue.Dequeue();
                collected.Add(current);

                foreach (var adjacent in new MapPoint(current).GetAdjacentCells())
                {
                    var next = adjacent.CellId;
                    if (!inside.Contains(next) || visited.Contains(next))
                        continue;
                    if (allowed != null && !allowed(next))
                        continue;

                    visited.Add(next);
                    queue.Enqueue(next);
                }
            }

            return collected.ToArray();
        }

        /// <summary>
        /// Longest movement distance between two cells of the walkable area, in movement cells.
        /// It is what the engagement bands are scaled on: a room and a plain do not offer the same
        /// possible range.
        /// </summary>
        private static int MeasureWalkableSpan(Map map)
        {
            var usableMask = FightPlacementLayoutCertifier.BuildUsableCellMask(map, out _);
            var walkable = LargestWalkableZone(map, usableMask);
            if (walkable.Count == 0)
                return 0;

            var fromAny = FightPlacementLayoutCertifier.ComputeDistances(map, usableMask, new[] { walkable[0] });
            var endA = walkable.OrderByDescending(cell => fromAny[cell]).ThenBy(cell => cell).First();
            var fromA = FightPlacementLayoutCertifier.ComputeDistances(map, usableMask, new[] { endA });

            return walkable.Max(cell => fromA[cell]);
        }

        private static void AddTarget(ICollection<FightPlacementEngagementTarget> targets,
            FightPlacementEngagementProfile profile, int minimumDistance, int maximumDistance, int span,
            int minimumLateralSeparation = 0)
        {
            if (minimumDistance < 1 || minimumDistance > span)
                return;

            var cappedMinimum = Math.Min(minimumDistance, MaximumGeneratedEngagementDistance);
            var cappedMaximum = Math.Min(Math.Max(maximumDistance, cappedMinimum), Math.Min(span, MaximumGeneratedEngagementDistance));
            if (cappedMaximum < cappedMinimum)
                return;

            targets.Add(new FightPlacementEngagementTarget(profile, cappedMinimum, cappedMaximum,
                Math.Max(0, minimumLateralSeparation)));
        }

        private static bool HasLateralSeparation(short firstAnchor, short secondAnchor, int minimumSeparation)
        {
            if (minimumSeparation <= 0)
                return true;

            var first = new MapPoint(firstAnchor);
            var second = new MapPoint(secondAnchor);
            return Math.Abs(first.X - second.X) >= minimumSeparation &&
                   Math.Abs(first.Y - second.Y) >= minimumSeparation;
        }

        private static Cell[] ToCells(Map map, IEnumerable<short> cellIds)
        {
            return cellIds.Select(id => map.Cells[id]).ToArray();
        }
    }
}

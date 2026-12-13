using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Immutable snapshot of a portal network's routing topology.
    /// Precomputes Entry→Exit and Entry→Chain mappings so they can be
    /// reused across many coverage queries (different caster positions,
    /// same portal layout).
    /// </summary>
    /// <remarks>
    /// <para>A portal network with fewer than 2 active portals cannot
    /// project spells — <see cref="CanProject"/> will be <c>false</c>
    /// and all coverage queries will return empty results.</para>
    ///
    /// <para>The topology is built from a set of portal cell positions.
    /// For each portal treated as the entry point, <c>GetLinks</c>
    /// determines the deterministic chain ending at the exit portal.
    /// Different entry points may route to different exits.</para>
    ///
    /// <para>Thread-safe for reads. Build a new instance when the portal
    /// layout changes (portal placed, removed, or activated/deactivated).</para>
    /// </remarks>
    public sealed class PortalNetworkTopology
    {
        /// <summary>
        /// Ordered list of portal cell IDs in this network.
        /// </summary>
        public IReadOnlyList<short> PortalCellIds { get; }

        /// <summary>
        /// Maps each entry portal CellId → exit portal CellId.
        /// </summary>
        public IReadOnlyDictionary<short, short> EntryToExit { get; }

        /// <summary>
        /// Maps each entry portal CellId → full chain of portal CellIds
        /// from entry to exit (inclusive).
        /// </summary>
        public IReadOnlyDictionary<short, IReadOnlyList<short>> EntryToChain { get; }

        /// <summary>
        /// Whether this network has enough portals (≥2) to project spells.
        /// </summary>
        public bool CanProject => PortalCellIds.Count >= 2;

        private PortalNetworkTopology(
            IReadOnlyList<short> portalCellIds,
            IReadOnlyDictionary<short, short> entryToExit,
            IReadOnlyDictionary<short, IReadOnlyList<short>> entryToChain)
        {
            PortalCellIds = portalCellIds;
            EntryToExit = entryToExit;
            EntryToChain = entryToChain;
        }

        /// <summary>
        /// Build the topology from a set of portal center cells.
        /// Returns <c>null</c> if the input is null/empty or if building fails.
        /// </summary>
        /// <param name="portalCells">Active portal center cells owned by the team.</param>
        /// <param name="map">The fight map (needed for cell lookups).</param>
        /// <returns>A new topology, or null.</returns>
        public static PortalNetworkTopology Build(IReadOnlyList<Cell> portalCells)
        {
            if (portalCells == null || portalCells.Count < 2)
                return null;

            // Deduplicate preserving original order (critical: GetLinks tiebreaker
            // depends on iteration order of the source list).
            var distinct = new List<Cell>();
            var seen = new HashSet<short>();
            foreach (var cell in portalCells)
            {
                if (cell != null && seen.Add(cell.Id))
                    distinct.Add(cell);
            }

            if (distinct.Count < 2)
                return null;

            var cellIds = distinct.Select(cell => cell.Id).ToList().AsReadOnly();

            // Convert to MapPoints preserving the same order as the real
            // FightPortalsManager.GetMarksMapPoint (portal insertion order).
            var portalPoints = distinct
                .Select(cell => new MapPoint(cell))
                .ToList();

            var entryToExit = new Dictionary<short, short>();
            var entryToChain = new Dictionary<short, IReadOnlyList<short>>();

            foreach (var entryCell in distinct)
            {
                var entryPoint = new MapPoint(entryCell);
                var links = PortalRouting.GetLinks(entryPoint, portalPoints);

                if (links == null || links.Count < 2)
                {
                    // This entry cannot form a valid chain — skip it
                    entryToExit[entryCell.Id] = entryCell.Id;
                    entryToChain[entryCell.Id] = new List<short> { entryCell.Id };
                    continue;
                }

                var chain = links.ToList().AsReadOnly();
                var exitId = chain[chain.Count - 1];

                entryToExit[entryCell.Id] = exitId;
                entryToChain[entryCell.Id] = chain;
            }

            return new PortalNetworkTopology(cellIds, entryToExit, entryToChain);
        }

        /// <summary>
        /// Get the exit portal CellId for a given entry portal.
        /// </summary>
        public short GetExit(short entryCellId)
        {
            return EntryToExit.TryGetValue(entryCellId, out var exit) ? exit : entryCellId;
        }

        /// <summary>
        /// Get the full chain from entry to exit.
        /// </summary>
        public IReadOnlyList<short> GetChain(short entryCellId)
        {
            return EntryToChain.TryGetValue(entryCellId, out var chain)
                ? chain
                : new List<short> { entryCellId };
        }
    }

    /// <summary>
    /// Re-implementation of the portal network routing algorithm
    /// (<c>FightPortalsManager.GetLinks</c>) as a static method with
    /// no dependency on a Fight instance. Used by
    /// <see cref="PortalNetworkTopology"/> to precompute routing.
    /// </summary>
    public static class PortalRouting
    {
        /// <summary>
        /// Identical to <c>FightPortalsManager.GetLinks</c> —
        /// greedy nearest-neighbor algorithm, deterministic.
        /// </summary>
        public static List<short> GetLinks(MapPoint startPoint, List<MapPoint> checkPoints)
        {
            if (checkPoints == null || checkPoints.Count == 0)
                return new List<short> { startPoint.CellId };

            if (checkPoints.Count == 1 && startPoint.CellId == checkPoints[0].CellId)
                return new List<short> { startPoint.CellId };

            // Build source list excluding the start point
            var source = new List<MapPoint>();
            for (int i = 0; i < checkPoints.Count; i++)
            {
                if (checkPoints[i].CellId != startPoint.CellId)
                    source.Add(checkPoints[i]);
            }

            var result = new List<short>();
            var current = startPoint;
            int remaining = source.Count + 1;

            while (remaining > 0)
            {
                remaining--;
                result.Add(current.CellId);

                int idx = source.FindIndex(p => p.CellId == current.CellId);
                if (idx != -1)
                    source.RemoveAt(idx);

                var closest = GetClosestPortalStatic(current, source);
                if (closest != null)
                    current = closest;
                else
                    break;
            }

            if (result.Count >= 2)
                return result;

            return new List<short> { startPoint.CellId };
        }

        private static MapPoint GetClosestPortalStatic(MapPoint refPoint, List<MapPoint> portals)
        {
            if (portals == null || portals.Count == 0)
                return null;

            var candidates = new List<MapPoint>();
            uint bestDist = 63;

            foreach (var point in portals)
            {
                uint dist = refPoint.ManhattanDistanceTo(point);
                if (dist < bestDist)
                {
                    candidates.Clear();
                    candidates.Add(point);
                    bestDist = dist;
                }
                else if (dist == bestDist)
                {
                    candidates.Add(point);
                }
            }

            if (candidates.Count == 0)
                return null;

            if (candidates.Count == 1)
                return candidates[0];

            // Tie-break: pick the portal with the largest positive-oriented angle
            // from the reference point, using a "nudge" point directly north.
            var nudge = new System.Drawing.Point(refPoint.X, refPoint.Y + 1);
            var sorted = candidates
                .OrderByDescending(p => GetPositiveOrientedAngleStatic(
                    new System.Drawing.Point(refPoint.X, refPoint.Y),
                    nudge,
                    new System.Drawing.Point(p.X, p.Y)))
                .ToList();

            return sorted[0];
        }

        private static double GetPositiveOrientedAngleStatic(
            System.Drawing.Point refCell,
            System.Drawing.Point cellA,
            System.Drawing.Point cellB)
        {
            int cmp = CompareAnglesStatic(refCell, cellA, cellB);
            switch (cmp)
            {
                case 0:
                    return 0.0;
                case 1:
                    return Math.PI;
                case 2:
                    return GetAngleStatic(refCell, cellA, cellB);
                case 3:
                    return 2.0 * Math.PI - GetAngleStatic(refCell, cellA, cellB);
                default:
                    return 0.0;
            }
        }

        private static double GetAngleStatic(
            System.Drawing.Point refCell,
            System.Drawing.Point cellA,
            System.Drawing.Point cellB)
        {
            double dAB = ComplexDist(cellA, cellB);
            double dRA = ComplexDist(refCell, cellA);
            double dRB = ComplexDist(refCell, cellB);
            return Math.Acos((dRA * dRA + dRB * dRB - dAB * dAB) / (2.0 * dRA * dRB));
        }

        private static double ComplexDist(System.Drawing.Point a, System.Drawing.Point b)
        {
            return Math.Sqrt(Math.Pow(a.X - b.X, 2.0) + Math.Pow(a.Y - b.Y, 2.0));
        }

        private static int CompareAnglesStatic(
            System.Drawing.Point refer,
            System.Drawing.Point start,
            System.Drawing.Point end)
        {
            var v1 = new System.Drawing.Point(start.X - refer.X, start.Y - refer.Y);
            var v2 = new System.Drawing.Point(end.X - refer.X, end.Y - refer.Y);
            int cross = v1.X * v2.Y - v1.Y * v2.X;
            if (cross > 0) return 2;
            if (cross < 0) return 3;
            bool v1PosX = v1.X >= 0;
            bool v2PosX = v2.X >= 0;
            bool v1PosY = v1.Y >= 0;
            bool v2PosY = v2.Y >= 0;
            if (v1PosX != v2PosX || v1PosY != v2PosY) return 1;
            return 0;
        }
    }

    /// <summary>
    /// Coverage query result for a portal network at a given caster position.
    /// Answers: "from cell C, which enemy cells can I hit through this network?"
    /// </summary>
    public sealed class PortalCoverage
    {
        private readonly PortalNetworkTopology _topology;
        private readonly MapPoint _casterPoint;
        private readonly Map _map;

        /// <summary>
        /// The network topology this coverage is based on.
        /// </summary>
        public PortalNetworkTopology Topology => _topology;

        /// <summary>
        /// The caster position (X, Y) this coverage was computed for.
        /// </summary>
        public MapPoint CasterPoint => _casterPoint;

        private PortalCoverage(PortalNetworkTopology topology, MapPoint casterPoint, Map map)
        {
            _topology = topology;
            _casterPoint = casterPoint;
            _map = map;
        }

        /// <summary>
        /// Compute coverage for a given network and caster position.
        /// Returns <c>null</c> if the network cannot project (fewer than 2 portals).
        /// </summary>
        public static PortalCoverage Compute(
            PortalNetworkTopology topology,
            Cell casterCell,
            Map map)
        {
            if (topology == null || !topology.CanProject || casterCell == null || map == null)
                return null;

            return new PortalCoverage(topology, new MapPoint(casterCell), map);
        }

        /// <summary>
        /// Get the projected cell when casting through a specific entry portal.
        /// </summary>
        /// <remarks>
        /// <para>In Dofus isometric coordinates, applying direction*step from
        /// the exit portal is <b>not</b> simple vector addition because EAST
        /// moves (+1,+1) and NORTH moves (-1,+1). The general formula is:</para>
        ///
        /// <para><c>projected = (exitX + dx - dy, exitY + dx + dy)</c></para>
        ///
        /// <para>where <c>dx = entry.X - caster.X</c> and
        /// <c>dy = entry.Y - caster.Y</c> (both signed).</para>
        ///
        /// <para>This is equivalent to what
        /// <c>FightPortalsManager.PreviewPortalProjection</c> computes
        /// with <c>OrientationToX</c> / <c>OrientationToY</c> /
        /// <c>GetCellInDirection</c>, but avoids the division-by-zero
        /// bug when dx=0 or dy=0.</para>
        /// </remarks>
        /// <returns>The projected cell, or <c>null</c> if outside the map.</returns>
        public Cell GetProjectedCell(short entryCellId)
        {
            if (!_topology.EntryToExit.TryGetValue(entryCellId, out var exitCellId))
                return null;

            var entryCell = _map.Cells[entryCellId];
            var exitCell = _map.Cells[exitCellId];
            if (entryCell == null || exitCell == null)
                return null;

            var entryPoint = new MapPoint(entryCell);
            var exitPoint = new MapPoint(exitCell);

            // Signed deltas: caster → entry portal
            int dx = entryPoint.X - _casterPoint.X;
            int dy = entryPoint.Y - _casterPoint.Y;

            // Isometric projection from exit portal
            int projectedX = exitPoint.X + dx - dy;
            int projectedY = exitPoint.Y + dx + dy;

            if (!MapPoint.IsInMap(projectedX, projectedY))
                return null;

            var projectedPoint = new MapPoint(projectedX, projectedY);
            return _map.Cells[projectedPoint.CellId];
        }

        /// <summary>
        /// Enumerate all cells that can be hit through this network
        /// from the current caster position. This is the union of
        /// projections through every entry portal.
        /// </summary>
        public HashSet<short> GetCoveredCellIds()
        {
            var covered = new HashSet<short>();
            foreach (var entryCellId in _topology.PortalCellIds)
            {
                var projected = GetProjectedCell(entryCellId);
                if (projected != null)
                    covered.Add(projected.Id);
            }
            return covered;
        }

        /// <summary>
        /// Check whether a specific target cell is covered (can be hit
        /// through at least one entry portal).
        /// </summary>
        public bool IsCellCovered(short targetCellId)
        {
            foreach (var entryCellId in _topology.PortalCellIds)
            {
                var projected = GetProjectedCell(entryCellId);
                if (projected != null && projected.Id == targetCellId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Check whether the caster can reach a target through the network,
        /// considering that the caster must be within <paramref name="spellRange"/>
        /// of the entry portal (Manhattan distance).
        /// </summary>
        /// <param name="targetCellId">The enemy cell to hit.</param>
        /// <param name="spellRange">The spell's cast range (Manhattan).</param>
        /// <returns>The entry CellId that works, or -1 if none.</returns>
        public short FindEntryThatHits(short targetCellId, int spellRange)
        {
            foreach (var entryCellId in _topology.PortalCellIds)
            {
                var entryCell = _map.Cells[entryCellId];
                if (entryCell == null)
                    continue;

                var entryPoint = new MapPoint(entryCell);
                if (entryPoint.ManhattanDistanceTo(_casterPoint) > spellRange)
                    continue;

                var projected = GetProjectedCell(entryCellId);
                if (projected != null && projected.Id == targetCellId)
                    return entryCellId;
            }
            return -1;
        }

        /// <summary>
        /// Find all entry portals within <paramref name="spellRange"/> of the
        /// caster, returning the (entryCellId, projectedCellId) pairs.
        /// </summary>
        public List<(short entryCellId, short projectedCellId)> GetReachableProjections(int spellRange)
        {
            var result = new List<(short, short)>();
            foreach (var entryCellId in _topology.PortalCellIds)
            {
                var entryCell = _map.Cells[entryCellId];
                if (entryCell == null)
                    continue;

                if (new MapPoint(entryCell).ManhattanDistanceTo(_casterPoint) > spellRange)
                    continue;

                var projected = GetProjectedCell(entryCellId);
                if (projected != null)
                    result.Add((entryCellId, projected.Id));
            }
            return result;
        }
    }

    /// <summary>
    /// Utility methods for portal coverage queries without requiring
    /// a full <see cref="PortalCoverage"/> instance.
    /// </summary>
    public static class PortalCoverageUtils
    {
        /// <summary>
        /// Quick check: can a portal network at the given cells hit a target
        /// from a caster position, using the specified spell range?
        /// Builds the topology on-the-fly — prefer <see cref="PortalCoverage"/>
        /// for repeated queries on the same network.
        /// </summary>
        public static bool CanHitTarget(
            IReadOnlyList<Cell> portalCells,
            Cell casterCell,
            short targetCellId,
            int spellRange,
            Map map)
        {
            var topology = PortalNetworkTopology.Build(portalCells);
            if (topology == null)
                return false;

            var coverage = PortalCoverage.Compute(topology, casterCell, map);
            if (coverage == null)
                return false;

            return coverage.FindEntryThatHits(targetCellId, spellRange) >= 0;
        }

        /// <summary>
        /// Returns the set of all cell IDs that can be hit from a caster
        /// position through the given portal cells.
        /// </summary>
        public static HashSet<short> GetCoveredCells(
            IReadOnlyList<Cell> portalCells,
            Cell casterCell,
            Map map)
        {
            var topology = PortalNetworkTopology.Build(portalCells);
            if (topology == null)
                return new HashSet<short>();

            var coverage = PortalCoverage.Compute(topology, casterCell, map);
            return coverage?.GetCoveredCellIds() ?? new HashSet<short>();
        }
    }
}

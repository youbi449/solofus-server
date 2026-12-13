using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Population
{
    internal sealed class PopulationGhostStore
    {
        private readonly Dictionary<int, PopulationGhost> m_ghostsById = new Dictionary<int, PopulationGhost>();
        private readonly Dictionary<int, List<int>> m_ghostIdsByMap = new Dictionary<int, List<int>>();
        private int m_tickCursor;

        public int Count => m_ghostsById.Count;

        public IReadOnlyList<PopulationGhost> GetGhostsOnMap(int mapId)
        {
            List<int> ids;
            if (!m_ghostIdsByMap.TryGetValue(mapId, out ids))
                return Array.Empty<PopulationGhost>();

            lock (ids)
            {
                return ids
                    .Select(id =>
                    {
                        PopulationGhost ghost;
                        return m_ghostsById.TryGetValue(id, out ghost) ? ghost : null;
                    })
                    .Where(ghost => ghost != null)
                    .ToArray();
            }
        }

        public bool TryGet(int ghostId, out PopulationGhost ghost)
        {
            return m_ghostsById.TryGetValue(ghostId, out ghost);
        }

        public void Add(PopulationGhost ghost)
        {
            if (ghost == null || ghost.MapId <= 0)
                return;

            m_ghostsById[ghost.Id] = ghost;

            List<int> mapList;
            if (!m_ghostIdsByMap.TryGetValue(ghost.MapId, out mapList))
            {
                mapList = new List<int>();
                m_ghostIdsByMap[ghost.MapId] = mapList;
            }

            lock (mapList)
            {
                if (!mapList.Contains(ghost.Id))
                    mapList.Add(ghost.Id);
            }
        }

        public bool Remove(int ghostId)
        {
            PopulationGhost ghost;
            if (!m_ghostsById.TryGetValue(ghostId, out ghost))
                return false;

            m_ghostsById.Remove(ghostId);

            List<int> mapList;
            if (m_ghostIdsByMap.TryGetValue(ghost.MapId, out mapList))
            {
                lock (mapList)
                {
                    mapList.Remove(ghostId);
                    if (mapList.Count == 0)
                        m_ghostIdsByMap.Remove(ghost.MapId);
                }
            }

            return true;
        }

        public int CountOnMap(int mapId)
        {
            List<int> ids;
            if (!m_ghostIdsByMap.TryGetValue(mapId, out ids))
                return 0;

            lock (ids)
                return ids.Count;
        }

        public int Tick(
            DateTime nowUtc,
            int budget,
            Func<int, Map> resolveMap,
            Func<Map, bool> isEligibleMap,
            Func<Map, bool> hasRealPlayer,
            int minMoveDelaySeconds,
            int maxMoveDelaySeconds,
            int mapChangeChancePercent,
            Random random)
        {
            if (budget <= 0 || m_ghostsById.Count == 0)
                return 0;

            var ghostIds = m_ghostsById.Keys.ToArray();
            if (ghostIds.Length == 0)
                return 0;

            var processed = 0;
            for (var step = 0; step < ghostIds.Length && processed < budget; step++)
            {
                var index = (m_tickCursor + step) % ghostIds.Length;
                var ghostId = ghostIds[index];
                PopulationGhost ghost;
                if (!m_ghostsById.TryGetValue(ghostId, out ghost))
                    continue;
                if (ghost.NextMoveUtc > nowUtc)
                    continue;

                var map = resolveMap?.Invoke(ghost.MapId);
                if (map == null || isEligibleMap != null && !isEligibleMap(map))
                {
                    ghost.NextMoveUtc = PopulationGhostTickPolicy.ScheduleNextMoveUtc(
                        nowUtc,
                        minMoveDelaySeconds,
                        maxMoveDelaySeconds,
                        random);
                    processed++;
                    continue;
                }

                if (hasRealPlayer != null && hasRealPlayer(map))
                {
                    ghost.NextMoveUtc = PopulationGhostTickPolicy.ScheduleNextMoveUtc(
                        nowUtc,
                        minMoveDelaySeconds,
                        maxMoveDelaySeconds,
                        random);
                    processed++;
                    continue;
                }

                if (ghost.ProfileType == PopulationProfileType.Traveller &&
                    PopulationGhostTickPolicy.ShouldChangeMap(mapChangeChancePercent, random))
                {
                    if (TryMigrateGhost(ghost, map, nowUtc, resolveMap, isEligibleMap, random))
                    {
                        ghost.NextMoveUtc = PopulationGhostTickPolicy.ScheduleNextMoveUtc(
                            nowUtc,
                            minMoveDelaySeconds,
                            maxMoveDelaySeconds,
                            random);
                        processed++;
                        continue;
                    }
                }

                if (PopulationGhostTickPolicy.TryPickWalkableCell(map, random, out var nextCellId))
                    ghost.CellId = nextCellId;

                ghost.NextMoveUtc = PopulationGhostTickPolicy.ScheduleNextMoveUtc(
                    nowUtc,
                    minMoveDelaySeconds,
                    maxMoveDelaySeconds,
                    random);
                processed++;
            }

            if (ghostIds.Length > 0)
                m_tickCursor = (m_tickCursor + processed) % ghostIds.Length;

            return processed;
        }

        private bool TryMigrateGhost(
            PopulationGhost ghost,
            Map currentMap,
            DateTime nowUtc,
            Func<int, Map> resolveMap,
            Func<Map, bool> isEligibleMap,
            Random random)
        {
            var neighbours = new[]
            {
                MapNeighbour.Top,
                MapNeighbour.Bottom,
                MapNeighbour.Left,
                MapNeighbour.Right,
            };

            for (var shuffle = neighbours.Length - 1; shuffle > 0; shuffle--)
            {
                var swapIndex = random.Next(shuffle + 1);
                var tmp = neighbours[shuffle];
                neighbours[shuffle] = neighbours[swapIndex];
                neighbours[swapIndex] = tmp;
            }

            foreach (var direction in neighbours)
            {
                var neighbour = currentMap.GetNeighbouringMap(direction);
                if (neighbour == null || isEligibleMap != null && !isEligibleMap(neighbour))
                    continue;

                if (PopulationTravelPolicy.IsReturnBlocked(
                    ghost.PreviousMapId,
                    ghost.PreviousMapBlockedUntilUtc,
                    neighbour.Id,
                    nowUtc))
                    continue;

                var borderCell = PopulationGhostTickPolicy.PickBorderCell(currentMap, direction, random);
                if (borderCell < 0)
                    continue;

                var destinationCellId = currentMap.GetCellAfterChangeMap(borderCell, direction);
                if (destinationCellId < 0 || destinationCellId >= neighbour.Cells.Length)
                    continue;

                var destinationCell = neighbour.Cells[destinationCellId];
                if (destinationCell == null || !destinationCell.Walkable || destinationCell.NonWalkableDuringRP)
                    continue;

                MoveGhostToMap(ghost, neighbour.Id, destinationCellId);
                ghost.PreviousMapId = currentMap.Id;
                ghost.PreviousMapBlockedUntilUtc = nowUtc;
                return true;
            }

            return false;
        }

        private void MoveGhostToMap(PopulationGhost ghost, int destinationMapId, short destinationCellId)
        {
            List<int> oldList;
            if (m_ghostIdsByMap.TryGetValue(ghost.MapId, out oldList))
            {
                lock (oldList)
                {
                    oldList.Remove(ghost.Id);
                    if (oldList.Count == 0)
                        m_ghostIdsByMap.Remove(ghost.MapId);
                }
            }

            ghost.MapId = destinationMapId;
            ghost.CellId = destinationCellId;

            List<int> newList;
            if (!m_ghostIdsByMap.TryGetValue(destinationMapId, out newList))
            {
                newList = new List<int>();
                m_ghostIdsByMap[destinationMapId] = newList;
            }

            lock (newList)
            {
                if (!newList.Contains(ghost.Id))
                    newList.Add(ghost.Id);
            }
        }
    }

    internal static class PopulationGhostTickPolicy
    {
        public static DateTime ScheduleNextMoveUtc(
            DateTime nowUtc,
            int minMoveDelaySeconds,
            int maxMoveDelaySeconds,
            Random random)
        {
            var minDelay = Math.Max(1, minMoveDelaySeconds);
            var maxDelay = Math.Max(minDelay, maxMoveDelaySeconds);
            var delaySeconds = random.Next(minDelay, maxDelay + 1);
            return nowUtc.AddSeconds(delaySeconds);
        }

        public static bool ShouldChangeMap(int mapChangeChancePercent, Random random)
        {
            var chance = Math.Max(0, Math.Min(100, mapChangeChancePercent));
            return random.Next(100) < chance;
        }

        public static bool TryPickWalkableCell(Map map, Random random, out short cellId)
        {
            cellId = 0;
            if (map?.Cells == null || map.Cells.Length == 0)
                return false;

            const int maxAttempts = 8;
            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                var candidate = map.Cells[random.Next(map.Cells.Length)];
                if (candidate == null || !candidate.Walkable || candidate.NonWalkableDuringRP)
                    continue;

                cellId = candidate.Id;
                return true;
            }

            return false;
        }

        public static short PickBorderCell(Map map, MapNeighbour direction, Random random)
        {
            if (map == null)
                return -1;

            var borderCells = MapPoint.GetBorderCells(direction)
                .Select(point => map.GetCell(point.CellId))
                .Where(cell => cell != null && cell.Walkable && !cell.NonWalkableDuringRP)
                .ToArray();

            if (borderCells.Length == 0)
                return -1;

            return borderCells[random.Next(borderCells.Length)].Id;
        }
    }

    internal static class PopulationGhostMaterializePolicy
    {
        public static int CalculateMaterializeCount(
            int ghostCountOnMap,
            int liveCountOnMap,
            int targetPerMap,
            int liveGlobalCount,
            int maxLiveGlobal)
        {
            var mapRoom = Math.Max(0, Math.Max(0, targetPerMap) - Math.Max(0, liveCountOnMap));
            var ghostRoom = Math.Max(0, ghostCountOnMap);
            var globalRoom = Math.Max(0, Math.Max(0, maxLiveGlobal) - Math.Max(0, liveGlobalCount));
            return Math.Min(Math.Min(mapRoom, ghostRoom), globalRoom);
        }
    }
}

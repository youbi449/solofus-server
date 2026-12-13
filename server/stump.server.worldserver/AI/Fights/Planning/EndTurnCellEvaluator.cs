using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingEndMovePlan
    {
        public KitingEndMovePlan(Cell cell, Path path, double score, string reason)
        {
            Cell = cell;
            Path = path;
            Score = score;
            Reason = reason;
        }

        public Cell Cell { get; }
        public Path Path { get; }
        public double Score { get; }
        public string Reason { get; }
    }

    public sealed class EndTurnCellEvaluator
    {
        public KitingEndMovePlan FindBestEndMove(
            KitingRequest request,
            PendingKitingEndMove pending,
            EnemyMovementThreatMap threatMap,
            IList<FightActor> enemies)
        {
            if (request == null || !request.IsValid || pending == null || request.Actor.Cell == null || enemies == null || !enemies.Any())
                return null;

            var actor = request.Actor;
            var current = BuildCandidate(request, pending, actor.Cell, actor.Position.Point, Path.GetEmptyPath(actor.Map, actor.Cell), threatMap, enemies);
            if (current == null)
                return null;

            if (!HasSafetyProblem(current) && current.MinEnemyDistance >= pending.DesiredRange)
                return null;

            var best = new[] { actor.Position.Point }
                .Concat(request.Environment.GetMoveZone())
                .Where(point => point != null && point.CellId >= 0 && point.CellId < actor.Map.Cells.Length)
                .GroupBy(point => point.CellId)
                .Select(group => group.First())
                .Select(point =>
                {
                    var cell = actor.Map.Cells[point.CellId];
                    Path path;
                    if (cell.Id == actor.Cell.Id)
                    {
                        path = Path.GetEmptyPath(actor.Map, actor.Cell);
                    }
                    else
                    {
                        path = request.Environment.Pathfinding.FindPath(actor.Position.Cell.Id, cell.Id, false);
                    }

                    return BuildCandidate(request, pending, cell, point, path, threatMap, enemies);
                })
                .Where(candidate => candidate != null)
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.PathCost)
                .FirstOrDefault();

            if (best == null || best.Cell.Id == actor.Cell.Id)
                return null;

            var requiredGain = HasSafetyProblem(current) ? 10d : 45d;
            if (best.Score <= current.Score + requiredGain)
                return null;

            return new KitingEndMovePlan(best.Cell, best.Path, best.Score, best.Reason);
        }

        private EndTurnCandidate BuildCandidate(
            KitingRequest request,
            PendingKitingEndMove pending,
            Cell cell,
            MapPoint point,
            Path path,
            EnemyMovementThreatMap threatMap,
            IList<FightActor> enemies)
        {
            if (cell == null || point == null)
                return null;

            var actor = request.Actor;
            var isCurrentCell = actor.Cell != null && cell.Id == actor.Cell.Id;
            if (!isCurrentCell && request.IsUsableMoveDestination != null && !request.IsUsableMoveDestination(cell))
                return null;

            if (isCurrentCell)
            {
                path = Path.GetEmptyPath(actor.Map, actor.Cell);
            }
            else
            {
                if (path == null || path.IsEmpty() || path.MPCost > actor.MP)
                    return null;
                if (request.IsAllowedMovePath != null && !request.IsAllowedMovePath(path))
                    return null;
                if (request.CanCompleteMoveAfterTackle != null && !request.CanCompleteMoveAfterTackle(path, cell))
                    return null;
            }

            var minThreatDistance = CastCellEvaluator.GetMinDistance(point, threatMap != null ? threatMap.ThreatPoints : Enumerable.Empty<MapPoint>());
            var minEnemyDistance = CastCellEvaluator.GetMinDistance(point, enemies.Select(enemy => enemy.Position.Point));
            var isThreatened = threatMap != null && threatMap.Contains(cell.Id);
            var hostileTrigger = request.IsHostileTriggerCell != null && request.IsHostileTriggerCell(cell);
            var enemyLosCount = enemies.Count(enemy => CanEnemySeeCell(request, enemy, cell));
            var brokenCurrentLos = enemies.Count(enemy => CanEnemySeeCell(request, enemy, actor.Cell) && !CanEnemySeeCell(request, enemy, cell));
            var adjacentEnemy = enemies.Any(enemy => enemy.Position.Point.ManhattanDistanceTo(point) <= 1);
            var preservesDamageActionRange = request.PreservesDamageActionRange == null || request.PreservesDamageActionRange(cell);
            var pathCost = path?.MPCost ?? 0;
            var score = Score(pending, request.Settings, minEnemyDistance, minThreatDistance, isThreatened, hostileTrigger, enemyLosCount, brokenCurrentLos, adjacentEnemy, preservesDamageActionRange, pathCost);
            var reason = string.Format("pending kite end cell {0} dist={1} threatened={2} trigger={3} los={4} breaksLos={5} score={6}",
                cell.Id, FormatDistance(minEnemyDistance), isThreatened, hostileTrigger, enemyLosCount, brokenCurrentLos, score);

            return new EndTurnCandidate(cell, path, minEnemyDistance, isThreatened, hostileTrigger, score, pathCost, reason);
        }

        private static bool HasSafetyProblem(EndTurnCandidate candidate)
        {
            return candidate.IsThreatened
                || candidate.HostileTrigger
                || candidate.MinEnemyDistance <= 1;
        }

        private static double Score(
            PendingKitingEndMove pending,
            KitingSettings settings,
            int minEnemyDistance,
            int minThreatDistance,
            bool isThreatened,
            bool hostileTrigger,
            int enemyLosCount,
            int brokenCurrentLos,
            bool adjacentEnemy,
            bool preservesDamageActionRange,
            int pathCost)
        {
            var normalizedEnemyDistance = minEnemyDistance == int.MaxValue ? pending.DesiredRange : minEnemyDistance;
            var normalizedThreatDistance = minThreatDistance == int.MaxValue ? pending.DesiredRange : minThreatDistance;
            var score = 0d;

            score += Math.Min(normalizedEnemyDistance, Math.Max(pending.DesiredRange, 8)) * 28d;
            score += Math.Min(normalizedThreatDistance, 8) * 16d;
            score -= Math.Abs(normalizedEnemyDistance - pending.DesiredRange) * 9d;

            if (isThreatened && pending.SafetyPolicy != KitingSafetyPolicy.None)
                score -= 520d;
            if (hostileTrigger)
                score -= 1000d;
            if (adjacentEnemy)
                score -= settings != null && settings.Profile == CombatRangeProfile.Melee ? 60d : 900d;

            if (settings != null && settings.PreferBreakLineOfSightAfterCast)
            {
                score += brokenCurrentLos * 70d;
                score -= enemyLosCount * 35d;
            }

            if (settings != null && settings.PreserveNextTurnCastRange)
                score += preservesDamageActionRange ? 85d : -85d;

            score -= pathCost * 8d;
            return score;
        }

        private static bool CanEnemySeeCell(KitingRequest request, FightActor enemy, Cell cell)
        {
            return request != null
                && request.Fight != null
                && enemy != null
                && enemy.Cell != null
                && cell != null
                && request.Fight.CanBeSeen(enemy.Cell, cell, false, request.Actor);
        }

        private static string FormatDistance(int distance)
        {
            return distance == int.MaxValue ? "none" : distance.ToString();
        }

        private sealed class EndTurnCandidate
        {
            public EndTurnCandidate(Cell cell, Path path, int minEnemyDistance, bool isThreatened, bool hostileTrigger, double score, int pathCost, string reason)
            {
                Cell = cell;
                Path = path;
                MinEnemyDistance = minEnemyDistance;
                IsThreatened = isThreatened;
                HostileTrigger = hostileTrigger;
                Score = score;
                PathCost = pathCost;
                Reason = reason;
            }

            public Cell Cell { get; }
            public Path Path { get; }
            public int MinEnemyDistance { get; }
            public bool IsThreatened { get; }
            public bool HostileTrigger { get; }
            public double Score { get; }
            public int PathCost { get; }
            public string Reason { get; }
        }
    }
}

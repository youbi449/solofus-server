using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class EnemyMovementThreatMap
    {
        public static readonly EnemyMovementThreatMap Empty = new EnemyMovementThreatMap(new HashSet<short>(), new List<MapPoint>());

        public EnemyMovementThreatMap(HashSet<short> threatenedCellIds, List<MapPoint> threatPoints)
        {
            ThreatenedCellIds = threatenedCellIds ?? new HashSet<short>();
            ThreatPoints = threatPoints ?? new List<MapPoint>();
        }

        public HashSet<short> ThreatenedCellIds { get; }
        public List<MapPoint> ThreatPoints { get; }

        public bool Contains(short cellId)
        {
            return ThreatenedCellIds.Contains(cellId);
        }
    }

    public sealed class ThreatMapBuilder
    {
        public EnemyMovementThreatMap Build(IFight fight, FightActor actor, IEnumerable<FightActor> enemies)
        {
            if (fight == null || actor == null || actor.Map == null || enemies == null)
                return EnemyMovementThreatMap.Empty;

            var threatenedCellIds = new HashSet<short>();
            var threatPoints = new List<MapPoint>();

            foreach (var enemy in enemies.Where(e => e != null && e.IsAlive() && e.Cell != null))
            {
                var enemyMp = System.Math.Max(0, enemy.Stats.MP.TotalMax);
                var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(fight, enemy));
                var reachablePoints = pathfinder.FindReachableCells(enemy.Position.Point, enemyMp)
                    .Concat(new[] { enemy.Position.Point });

                foreach (var point in reachablePoints)
                {
                    AddThreatPoint(actor, point, threatenedCellIds, threatPoints);

                    foreach (var adjacent in point.GetAdjacentCells())
                        AddThreatPoint(actor, adjacent, threatenedCellIds, threatPoints);
                }
            }

            return new EnemyMovementThreatMap(threatenedCellIds, threatPoints);
        }

        private static void AddThreatPoint(
            FightActor actor,
            MapPoint point,
            HashSet<short> threatenedCellIds,
            IList<MapPoint> threatPoints)
        {
            if (actor == null || actor.Map == null || point == null || point.CellId < 0 || point.CellId >= actor.Map.Cells.Length)
                return;

            var cell = actor.Map.Cells[point.CellId];
            if (cell == null || !cell.Walkable)
                return;

            if (threatenedCellIds.Add(point.CellId))
                threatPoints.Add(point);
        }
    }
}

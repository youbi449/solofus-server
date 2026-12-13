using System;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.Game.Population.Activities
{
    public class IdleActivity : IPopulationActivity
    {
        private static readonly Random s_random = new Random();
        private static readonly object s_randomLock = new object();

        public string Name => "Idle";

        public bool IsComplete => false;

        public void Start(PopulationCharacter character)
        {
        }

        public void Tick(PopulationCharacter character)
        {
            if (character == null || character.Map == null || character.IsMoving())
                return;

            var map = character.Map;
            if (map.Cells == null || map.Cells.Length == 0)
                return;

            var origin = character.Position.Point;
            var pathfinder = new Pathfinder(map.CellsInfoProvider);
            const int maxAttempts = 10;

            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                var cell = map.Cells[GetRandomCellIndex(map.Cells.Length)];
                if (cell == null || cell.Id == character.Cell.Id || !cell.Walkable || cell.NonWalkableDuringRP)
                    continue;
                if (!IsLocalDistance(origin.EuclideanDistanceTo(new MapPoint(cell))))
                    continue;

                var path = pathfinder.FindPath(character.Cell.Id, cell.Id, false);
                if (path == null || path.IsEmpty() || path.MPCost > 6)
                    continue;

                character.PerformVisualMove(path);
                return;
            }
        }

        public void Stop(PopulationCharacter character)
        {
        }

        internal static bool IsLocalDistance(double distance)
        {
            return distance >= 2 && distance <= 6;
        }

        private static int GetRandomCellIndex(int cellCount)
        {
            if (cellCount <= 0)
                return 0;

            lock (s_randomLock)
                return s_random.Next(cellCount);
        }
    }
}

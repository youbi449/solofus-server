using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Actions
{
    /// <summary>
    /// Recule de quelques cases par rapport à l'ennemi le plus proche,
    /// sans traverser toute la map. Le but est de rester assez proche
    /// pour revenir taper au tour suivant.
    /// </summary>
    public class RetreatFromAction : AIAction
    {
        private const int MaxRetreatCells = 3;

        public RetreatFromAction(FightActor fighter)
            : base(fighter)
        {
        }

        protected override RunStatus Run(object context)
        {
            if (!Fighter.CanMove())
                return RunStatus.Failure;

            var brain = Fighter.Brain;
            if (brain == null)
                return RunStatus.Failure;

            var nearestEnemy = brain.Environment.GetNearestEnemy();
            if (nearestEnemy == null)
                return RunStatus.Failure;

            // Si l'ennemi est déjà loin, pas besoin de reculer
            var currentDistance = Fighter.Position.Point.ManhattanDistanceTo(nearestEnemy.Position.Point);
            if (currentDistance > MaxRetreatCells + 1)
                return RunStatus.Success;

            // Direction opposée à l'ennemi
            var orientation = nearestEnemy.Position.Point.OrientationTo(Fighter.Position.Point);
            var retreatDistance = (short)System.Math.Min(MaxRetreatCells, Fighter.MP);

            if (retreatDistance <= 0)
                return RunStatus.Failure;

            var destination = Fighter.Position.Point.GetCellInDirection(orientation, retreatDistance);
            if (destination == null)
                return RunStatus.Failure;

            var moveAction = new MoveAction(Fighter, destination);
            return moveAction.YieldExecute(context);
        }
    }
}

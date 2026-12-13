using Stump.Server.WorldServer.Game.Actors.Fight;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Actions
{
    public class FleeAction : AIAction
    {
        public FleeAction(FightActor fighter)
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

            var fleeCell = brain.Environment.GetCellToFlee();

            if (fleeCell == null)
                return RunStatus.Failure;

            if (fleeCell.Id == Fighter.Cell.Id)
                return RunStatus.Success;

            var moveaction = new MoveAction(Fighter, fleeCell);
            return moveaction.YieldExecute(context);
        }
    }
}
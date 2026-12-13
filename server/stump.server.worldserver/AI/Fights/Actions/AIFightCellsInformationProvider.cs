using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.AI.Fights.Actions
{
    public class AIFightCellsInformationProvider : FigthCellsInformationProvider
    {
        public AIFightCellsInformationProvider(IFight fight, FightActor fighter)
            : base(fight)
        {
            Fighter = fighter;
        }

        public FightActor Fighter
        {
            get;
            private set;
        }

        public override bool IsCellWalkable(short cell)
        {            
            // ignore the cell where the fighter already is (in case we perform pathfinding with others cells and suppose the fighter has already moved)
            if (Fighter.Cell.Id == cell)
                return true;

            var bombWallCells = Fight.GetTriggers()
                .OfType<Wall>()
                .Where(wall => wall.CenterCell != null)
                .Select(wall => wall.CenterCell.Id);

            return !IsBombWallCell(bombWallCells, cell)
                && base.IsCellWalkable(cell);
        }

        public static bool IsBombWallCell(IEnumerable<short> wallCellIds, short cellId)
        {
            return wallCellIds != null && wallCellIds.Contains(cellId);
        }

        public override CellInformation GetCellInformation(short cell)
        {
            return new CellInformation(Fight.Map.Cells[cell], IsCellWalkable(cell), true, true, 1, null, null);
        }
    }
}

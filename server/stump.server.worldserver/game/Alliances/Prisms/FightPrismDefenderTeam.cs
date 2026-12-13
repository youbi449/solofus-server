using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;

namespace Stump.Server.WorldServer.Game.Alliances.Prisms
{
    /// <summary>Equipe defenseuse d'un combat de prisme : le prisme (monstre) puis les membres de son alliance.</summary>
    public class FightPrismDefenderTeam : FightTeam
    {
        public FightPrismDefenderTeam(TeamEnum id, Cell[] placementCells) : base(id, placementCells)
        {
        }

        public override TeamTypeEnum TeamType => TeamTypeEnum.TEAM_TYPE_MONSTER;

        public override FighterRefusedReasonEnum CanJoin(Character character)
        {
            var fight = Fight as FightPvPr;
            if (fight?.Prism == null || character.AllianceMember?.Alliance != fight.Prism.Alliance)
                return FighterRefusedReasonEnum.WRONG_ALLIANCE;

            if (Fight.Map.GetBlueFightPlacement().Count() < Fighters.Count() + 1)
                return FighterRefusedReasonEnum.TEAM_LIMITED_BY_MAINCHARACTER;

            return base.CanJoin(character);
        }
    }
}

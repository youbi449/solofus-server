using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Fights.Teams
{
    /// <summary>
    /// Team used by population actors in real ambient PvM fights.
    /// It deliberately has no CharacterFighter or connected client.
    /// </summary>
    public sealed class FightPopulationTeam : FightTeamWithLeader<CompanionActor>
    {
        public FightPopulationTeam(TeamEnum id, Cell[] placementCells)
            : base(id, placementCells)
        {
        }

        public override TeamTypeEnum TeamType => TeamTypeEnum.TEAM_TYPE_PLAYER;
    }
}

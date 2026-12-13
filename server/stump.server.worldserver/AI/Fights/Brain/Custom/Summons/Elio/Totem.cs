using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.TOTEM_ELIOTROPE)]
    public class Totem : Brain
    {
        public Totem(AIFighter fighter) : base(fighter)
        {
        }
    }
}

using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.MEGABOMBE)]
    public class Megabombe : Brain
    {
        public Megabombe(AIFighter fighter) : base(fighter)
        {
        }
    }
}

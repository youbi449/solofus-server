using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.STRATEGE_IOP)]
    public class StrategeBrain : Brain
    {
        public StrategeBrain(AIFighter fighter) : base(fighter)
        {
        }
    }
}

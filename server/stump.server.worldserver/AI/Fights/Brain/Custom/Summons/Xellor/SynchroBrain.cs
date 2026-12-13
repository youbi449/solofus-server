using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.SYNCHRO)]
    public class SynchroBrain : Brain
    {
        public SynchroBrain(AIFighter fighter)
            : base(fighter)
        {
        }
    }
}

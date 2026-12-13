using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.TOFU_DODU_4562)]
    public class TofuGodin : TofuBrain
    {
        public TofuGodin(AIFighter fighter)
            : base(fighter)
        {
        }
    }
}

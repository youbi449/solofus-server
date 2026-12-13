using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.TOFU_NOIR_4561)]
    [BrainIdentifier(5131)]
    public class Tofu : TofuBrain
    {
        public Tofu(AIFighter fighter)
            : base(fighter)
        {
        }
    }
}

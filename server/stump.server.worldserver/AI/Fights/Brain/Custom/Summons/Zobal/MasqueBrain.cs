using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons.Ani
{
    [BrainIdentifier(new int[] { 5152 })]
    class MasqueBrain : Brain
    {
        public MasqueBrain(AIFighter fighter)
            : base(fighter)
        {
        }
    }
}

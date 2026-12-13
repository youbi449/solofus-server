using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class EnutrofRotationBook : BreedRotationBook
    {
        public override string Name => "Enutrof";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Controller, 4, 8);
        }
    }
}

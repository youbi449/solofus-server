using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class HuppermageRotationBook : BreedRotationBook
    {
        public override string Name => "Huppermage";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Controller, 3, 6);
        }
    }
}

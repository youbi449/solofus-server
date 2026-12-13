using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class RoublardRotationBook : BreedRotationBook
    {
        public override string Name => "Roublard";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayPlannerTurn(
                ctx,
                actions,
                AdventurerCombatRole.Controller,
                3,
                6,
                RoublardBombAdvisor.CollectWallPreparationIntent);
        }
    }
}

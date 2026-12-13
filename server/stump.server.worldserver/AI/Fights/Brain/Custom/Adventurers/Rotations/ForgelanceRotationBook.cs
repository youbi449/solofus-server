namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class ForgelanceRotationBook : BreedRotationBook
    {
        public override string Name => "Forgelance";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Controller, 2, 6);
        }
    }
}

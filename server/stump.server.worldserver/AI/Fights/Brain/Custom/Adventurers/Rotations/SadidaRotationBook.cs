namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class SadidaRotationBook : BreedRotationBook
    {
        public override string Name => "Sadida";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Controller, 4, 6);
        }
    }
}

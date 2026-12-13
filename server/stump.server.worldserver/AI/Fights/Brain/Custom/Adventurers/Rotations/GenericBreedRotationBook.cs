namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class GenericBreedRotationBook : BreedRotationBook
    {
        public override string Name => "Generic";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayPlannerTurn(ctx, actions, AdventurerCombatRole.DamageDealer, 2, 6);
        }
    }
}

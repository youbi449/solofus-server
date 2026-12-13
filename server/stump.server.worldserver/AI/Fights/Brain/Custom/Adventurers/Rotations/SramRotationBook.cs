namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    using Policies;

    public sealed class SramRotationBook : BreedRotationBook
    {
        public override string Name => "Sram";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            SramPhaseController.PrepareTurn(ctx, actions);
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.RangedDamage, 3, 6);
        }
    }
}

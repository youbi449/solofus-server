namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class CraRotationBook : BreedRotationBook
    {
        public override string Name => "Cra";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.RangedDamage, 6, 10);
        }
    }
}

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class IopRotationBook : BreedRotationBook
    {
        public override string Name => "Iop";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.MeleeBruiser, 1, 4);
        }
    }
}

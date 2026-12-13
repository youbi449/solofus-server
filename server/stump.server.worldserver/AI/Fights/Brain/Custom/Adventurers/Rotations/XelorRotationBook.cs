namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class XelorRotationBook : BreedRotationBook
    {
        public override string Name => "Xelor";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            // Let the telefrag advisor see the original turn state first. If
            // a dominant hit is already legal, moving before the advisor can
            // make that hit disappear and leave the Xelor with a full AP bar.
            // The normal planner still applies the shared movement policy
            // after the advisor when no immediate hit is available.
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Controller, 3, 5);
        }
    }
}

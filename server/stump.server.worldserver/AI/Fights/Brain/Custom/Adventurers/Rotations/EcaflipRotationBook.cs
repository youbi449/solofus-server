using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class EcaflipRotationBook : BreedRotationBook
    {
        public override string Name => "Ecaflip";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx == null || actions == null)
                return;

            // Ecaflip spell priorities live in EcaflipAdventurerPolicy.
            // Movement, attack positioning and final cells stay in the shared policy.
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.RangedDamage, 3, 5);
        }
    }
}

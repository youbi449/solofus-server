using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations
{
    public sealed class EniripsaRotationBook : BreedRotationBook
    {
        public override string Name => "Eniripsa";

        public override void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            var policy = AdventurerBreedPolicyRegistry.Instance.Resolve(PlayableBreedEnum.Eniripsa)
                as EniripsaAdventurerPolicy;
            policy?.ConfigureMovementForElement(ctx?.DominantElement ?? AdventurerElement.Unknown);
            PlayStandardTurn(ctx, actions, AdventurerCombatRole.Healer, 3, 6);
        }
    }
}

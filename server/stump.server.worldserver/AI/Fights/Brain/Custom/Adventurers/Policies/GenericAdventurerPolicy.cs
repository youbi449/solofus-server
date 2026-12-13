using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class GenericAdventurerPolicy : AdventurerBreedPolicy
    {
        public GenericAdventurerPolicy(PlayableBreedEnum breed)
            : base(breed, "Generic fallback movement policy", 2, 6, false, 10d, 8d, 2d)
        {
        }
    }
}

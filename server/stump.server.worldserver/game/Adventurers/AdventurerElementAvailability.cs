using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    public static class AdventurerElementAvailability
    {
        public static bool IsAllowed(PlayableBreedEnum breed, ElementType element)
        {
            return IsAllowed(breed, element, ushort.MaxValue);
        }

        public static bool IsAllowed(PlayableBreedEnum breed, ElementType element, ushort level)
        {
            if (element == ElementType.Air && breed == PlayableBreedEnum.Enutrof)
            {
                return EnutrofTacticalEvaluator.IsElementAvailable(
                    AdventurerElement.Air,
                    level);
            }

            if (element == ElementType.Air && breed == PlayableBreedEnum.Sadida)
            {
                return SadidaTacticalEvaluator.IsElementAvailable(
                    AdventurerElement.Air,
                    level);
            }

            // Osamodas Water has no direct Water attack spell before Geyser (learned
            // at level 62); below that it can only summon, so the build is disabled
            // until it has at least one Water attack spell.
            if (breed == PlayableBreedEnum.Osamodas
                && element == ElementType.Water
                && level < 62)
            {
                return false;
            }

            // Cra Earth only has Flèche Punitive (limited casts) before Flèche
            // Destructrice (learned at level 62); below that it wanders between
            // casts, so the build is disabled until it has a reliable Earth damage spell.
            if (breed == PlayableBreedEnum.Cra
                && element == ElementType.Earth
                && level < 62)
            {
                return false;
            }

            return breed != PlayableBreedEnum.Roublard
                || element != ElementType.Earth
                || level >= 69;
        }
    }
}

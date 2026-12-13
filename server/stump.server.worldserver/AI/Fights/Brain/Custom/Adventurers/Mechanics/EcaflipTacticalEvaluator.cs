using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Target gate for the current 2.73 Roue de la Fortune spell (12863).
    /// Roue is a normal targeted utility spell: it can target a live enemy or
    /// a live friendly actor and has no legacy critical-setup follow-up.
    /// </summary>
    public static class EcaflipRoueTargetGate
    {
        public const int RoueDeLaFortuneSpellId = 12863;

        public static bool IsAllowed(AdventurerContext context, AdventurerCandidate candidate)
        {
            if (context == null || context.Breed != PlayableBreedEnum.Ecaflip)
                return true;

            if (candidate == null
                || candidate.SpellId != RoueDeLaFortuneSpellId
                || candidate.Target == null)
            {
                return false;
            }

            return IsLiveMember(context.Enemies, candidate.Target)
                || IsLiveMember(context.Allies, candidate.Target);
        }

        private static bool IsLiveMember(IEnumerable<FightActor> actors, FightActor target)
        {
            return (actors ?? Enumerable.Empty<FightActor>())
                .Any(actor => actor == target && actor.IsAlive());
        }
    }
}

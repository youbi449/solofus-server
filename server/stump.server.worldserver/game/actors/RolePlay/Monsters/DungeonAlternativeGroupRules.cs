using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters
{
    public static class DungeonAlternativeGroupRules
    {
        public const int MinimumMonsterCount = 4;

        public static int SelectKey(IEnumerable<int> alternativeKeys, int partySize)
        {
            if (alternativeKeys == null)
                return 0;

            var keys = alternativeKeys.ToList();
            if (keys.Count == 0)
                return 0;

            var size = partySize < 1 ? 1 : partySize;
            var eligible = keys.Where(key => key <= size).ToList();
            return eligible.Count == 0 ? keys.Min() : eligible.Max();
        }

        public static int CountPartyMembers(IEnumerable<FightActor> fighters)
        {
            if (fighters == null)
                return 0;

            return fighters.Count(IsPartyMember);
        }

        public static bool IsPartyMember(FightActor fighter)
        {
            if (fighter == null || fighter.IsSummoned())
                return false;

            return fighter is CharacterFighter || fighter is CompanionActor;
        }

        public static int SelectWaveCompositionKey(int partySize)
        {
            return partySize < 5 ? 1 : partySize;
        }

        public static int SelectWaveSpawnCount(int partySize)
        {
            return partySize < MinimumMonsterCount ? MinimumMonsterCount : partySize;
        }
    }
}

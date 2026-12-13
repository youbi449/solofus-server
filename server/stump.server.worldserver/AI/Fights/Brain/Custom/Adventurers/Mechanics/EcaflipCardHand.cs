using System;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class EcaflipCardHand
    {
        public const int MaxCards = 4;

        private static readonly int[] s_rankStates = { 5461, 5462, 5463, 5464 };

        public static int Count(FightActor fighter)
        {
            return fighter == null ? 0 : CountHandSize(fighter.HasState);
        }

        public static int CountHandSize(Func<int, bool> hasState)
        {
            if (hasState == null)
                return 0;

            for (var rank = s_rankStates.Length; rank > 0; rank--)
            {
                if (hasState(s_rankStates[rank - 1]))
                    return rank;
            }

            return 0;
        }

        public static bool IsEmpty(FightActor fighter)
        {
            return Count(fighter) == 0;
        }

        public static bool IsFull(FightActor fighter)
        {
            return Count(fighter) >= MaxCards;
        }
    }
}

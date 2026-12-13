using System;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class SpecialSpellRule
    {
        public Func<AdventurerContext, AdventurerCandidate, bool> Allow { get; set; }

        public Func<AdventurerContext, AdventurerCandidate, double> Bonus { get; set; }

        public int[] FollowUpSpellIds { get; set; }
    }
}

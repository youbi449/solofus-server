using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Spells.Contracts.RotationCoverage;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public static class SpecialSpellRuleContractBridge
    {
        public static IReadOnlyList<int> GetPlannerDeniedSpellIds()
        {
            var report = new RotationDocCoverage().BuildReport();
            return report.Entries
                .Where(entry => entry.Status == RotationCoverageStatus.ObservedNoEffect
                    || entry.Status == RotationCoverageStatus.RejectedByRule
                    || entry.Status == RotationCoverageStatus.PayloadOnly)
                .Select(entry => entry.SpellId)
                .Distinct()
                .ToList();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerIntentConflict
    {
        public AdventurerIntentConflict(string key, IReadOnlyList<AdventurerCandidate> candidates)
        {
            Key = key;
            Candidates = candidates ?? new List<AdventurerCandidate>();
        }

        public string Key { get; }

        public IReadOnlyList<AdventurerCandidate> Candidates { get; }
    }

    internal static class AdventurerIntentConflictDetector
    {
        public static IReadOnlyList<AdventurerIntentConflict> Find(
            IEnumerable<AdventurerCandidate> candidates)
        {
            var proposals = (candidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null)
                .ToList();
            var conflicts = new List<AdventurerIntentConflict>();

            // Two modules cannot reserve the same spell/target while asking
            // for different cells. The common planner cannot execute both
            // versions from one live board snapshot.
            foreach (var group in proposals
                .Where(candidate => candidate.SpellId > 0)
                .GroupBy(candidate => string.Format(
                    "spell={0};target={1}",
                    candidate.SpellId,
                    candidate.Target != null ? candidate.Target.Id : candidate.TargetId))
                .Where(group => group
                    .Select(candidate => string.Format(
                        "cast={0};move={1}",
                        candidate.CastCellId,
                        candidate.MoveCell != null ? candidate.MoveCell.Id : (short)-1))
                    .Distinct(StringComparer.Ordinal)
                    .Count() > 1))
            {
                conflicts.Add(new AdventurerIntentConflict(group.Key, group.ToArray()));
            }

            // Different modules asking for mutually exclusive setup actions on
            // the same turn is also a conflict when both reserve all current
            // PA. It is safer to report it than to silently choose by order.
            foreach (var group in proposals
                .Where(candidate => candidate.IsSetup && candidate.ReservedAp > 0)
                .GroupBy(candidate => candidate.IntentSource ?? "unknown")
                .SelectMany(first => proposals
                    .Where(candidate => candidate.IsSetup
                        && candidate.ReservedAp > 0
                        && !string.Equals(candidate.IntentSource, first.Key, StringComparison.Ordinal))
                    .Select(candidate => new { First = first, Candidate = candidate })))
            {
                var first = group.First.FirstOrDefault();
                if (first == null || group.Candidate == null)
                    continue;

                var sources = new[] { first.IntentSource, group.Candidate.IntentSource }
                    .Where(source => !string.IsNullOrWhiteSpace(source))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (sources.Length < 2)
                    continue;

                var key = "reserved_setup=" + string.Join(",", sources.OrderBy(source => source));
                if (conflicts.Any(existing => string.Equals(existing.Key, key, StringComparison.Ordinal)))
                    continue;

                conflicts.Add(new AdventurerIntentConflict(key, new[] { first, group.Candidate }));
            }

            return conflicts;
        }
    }
}

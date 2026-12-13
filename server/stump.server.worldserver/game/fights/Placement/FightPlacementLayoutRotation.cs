using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Fights.Placement
{
    public sealed class FightPlacementLayoutRotationCandidate
    {
        public FightPlacementLayoutRotationCandidate(int id, string kind)
        {
            Id = id;
            ProfileKey = FightPlacementLayoutRotation.GetProfileKey(kind);
        }

        public int Id { get; private set; }

        public string ProfileKey { get; private set; }
    }

    public static class FightPlacementLayoutRotation
    {
        public static int[] GetEligibleLayoutIds(IEnumerable<FightPlacementLayoutRotationCandidate> activeLayouts,
            int? currentLayoutId, int fightsOnCurrentLayout, int? pinnedLayoutId)
        {
            var candidates = (activeLayouts ?? Enumerable.Empty<FightPlacementLayoutRotationCandidate>())
                .Where(candidate => candidate != null)
                .GroupBy(candidate => candidate.Id)
                .Select(group => group.First())
                .ToArray();
            var eligibleIds = GetEligibleLayoutIds(candidates.Select(candidate => candidate.Id), currentLayoutId,
                fightsOnCurrentLayout, pinnedLayoutId);

            if (eligibleIds.Length <= 1 || !currentLayoutId.HasValue)
                return eligibleIds;

            var current = candidates.FirstOrDefault(candidate => candidate.Id == currentLayoutId.Value);
            if (current == null || string.IsNullOrEmpty(current.ProfileKey))
                return eligibleIds;

            var differentProfiles = eligibleIds.Where(id =>
            {
                var candidate = candidates.First(entry => entry.Id == id);
                return !string.Equals(candidate.ProfileKey, current.ProfileKey, System.StringComparison.OrdinalIgnoreCase);
            }).ToArray();

            return differentProfiles.Length > 0 ? differentProfiles : eligibleIds;
        }

        public static int[] GetEligibleLayoutIds(IEnumerable<int> activeLayoutIds, int? currentLayoutId,
            int fightsOnCurrentLayout, int? pinnedLayoutId)
        {
            var activeIds = activeLayoutIds.Distinct().OrderBy(id => id).ToArray();

            if (activeIds.Length == 0)
                return new int[0];

            if (pinnedLayoutId.HasValue && activeIds.Contains(pinnedLayoutId.Value))
                return new[] { pinnedLayoutId.Value };

            // A layout is used for one newly created fight. A zero count is kept for an
            // explicitly initialized state row, where the current layout has not been consumed yet.
            if (currentLayoutId.HasValue && activeIds.Contains(currentLayoutId.Value) && fightsOnCurrentLayout <= 0)
                return new[] { currentLayoutId.Value };

            var nextIds = currentLayoutId.HasValue
                ? activeIds.Where(id => id != currentLayoutId.Value).ToArray()
                : activeIds;

            return nextIds.Length > 0 ? nextIds : activeIds;
        }

        public static string GetProfileKey(string kind)
        {
            if (string.IsNullOrWhiteSpace(kind))
                return null;

            var separator = kind.IndexOf(':');
            return (separator >= 0 ? kind.Substring(separator + 1) : kind).Trim().ToLowerInvariant();
        }
    }
}

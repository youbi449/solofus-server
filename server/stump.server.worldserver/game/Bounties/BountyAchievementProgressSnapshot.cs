using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Server.WorldServer.Game;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyAchievementProgressSnapshot
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly Dictionary<int, int> m_countsByArea;
        private readonly Dictionary<int, int> m_countsBySubArea;
        private readonly Dictionary<int, int> m_countsByObjectiveType;
        private readonly Dictionary<int, int> m_rankByArea;
        private readonly int[] m_countsByMinimumRarity;

        private BountyAchievementProgressSnapshot(
            int total,
            Dictionary<int, int> countsByArea,
            Dictionary<int, int> countsBySubArea,
            Dictionary<int, int> countsByObjectiveType,
            int[] countsByMinimumRarity,
            Dictionary<int, int> rankByArea)
        {
            Total = Math.Max(0, total);
            m_countsByArea = countsByArea ?? new Dictionary<int, int>();
            m_countsBySubArea = countsBySubArea ?? new Dictionary<int, int>();
            m_countsByObjectiveType = countsByObjectiveType ?? new Dictionary<int, int>();
            m_countsByMinimumRarity = countsByMinimumRarity ?? new int[4];
            m_rankByArea = rankByArea ?? new Dictionary<int, int>();
        }

        public int Total { get; }

        public static BountyAchievementProgressSnapshot Empty { get; } =
            new BountyAchievementProgressSnapshot(0, null, null, null, null, null);

        public static BountyAchievementProgressSnapshot Load(int characterId)
        {
            if (characterId <= 0)
                return Empty;

            try
            {
                return ExecuteDb(() =>
                {
                    var completions = WorldServer.Instance.DBAccessor.Database
                        .Query<CompletionRow>(
                            @"SELECT AreaId, SubAreaId, ObjectiveType, Rarity
                              FROM bounty_contract_completions
                              WHERE CharacterId = @0",
                            characterId)
                        .ToList();

                    var reputationRows = WorldServer.Instance.DBAccessor.Database
                        .Query<ReputationRow>(
                            @"SELECT AreaId, ReputationXp
                              FROM bounty_zone_reputations
                              WHERE CharacterId = @0",
                            characterId)
                        .ToList();

                    var countsByMinimumRarity = new int[4];
                    foreach (var completion in completions)
                    {
                        var rank = Math.Max(0, Math.Min(3, BountyContractCompletionService.GetRarityRank(completion.Rarity)));
                        for (var minRank = 0; minRank <= rank; minRank++)
                            countsByMinimumRarity[minRank]++;
                    }

                    return new BountyAchievementProgressSnapshot(
                        completions.Count,
                        completions
                            .Where(row => row.AreaId >= 0)
                            .GroupBy(row => row.AreaId)
                            .ToDictionary(group => group.Key, group => group.Count()),
                        completions
                            .Where(row => row.SubAreaId > 0)
                            .GroupBy(row => row.SubAreaId)
                            .ToDictionary(group => group.Key, group => group.Count()),
                        completions
                            .GroupBy(row => row.ObjectiveType)
                            .ToDictionary(group => group.Key, group => group.Count()),
                        countsByMinimumRarity,
                        reputationRows
                            .Where(row => row.AreaId > 0)
                            .GroupBy(row => row.AreaId)
                            .ToDictionary(
                                group => group.Key,
                                group => BountyReputationService.GetRankForXp(group.Max(row => Math.Max(0, row.ReputationXp)))));
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyAchievementProgressSnapshot] Failed to load bounty achievement snapshot for character {0}", characterId);
                return Empty;
            }
        }

        public int CountByArea(int areaId)
        {
            return GetCount(m_countsByArea, areaId);
        }

        public int CountByAreas(IEnumerable<int> areaIds)
        {
            return (areaIds ?? Enumerable.Empty<int>())
                .Distinct()
                .Sum(CountByArea);
        }

        public int CountBySubArea(int subAreaId)
        {
            return GetCount(m_countsBySubArea, subAreaId);
        }

        public int CountByObjectiveType(int objectiveType)
        {
            return GetCount(m_countsByObjectiveType, objectiveType);
        }

        public int CountByMinimumRarity(int minRank)
        {
            var safeRank = Math.Max(0, Math.Min(3, minRank));
            return m_countsByMinimumRarity.Length > safeRank ? m_countsByMinimumRarity[safeRank] : 0;
        }

        public int GetRank(int areaId)
        {
            return GetCount(m_rankByArea, areaId);
        }

        private static int GetCount(IReadOnlyDictionary<int, int> values, int key)
        {
            int value;
            return values != null && values.TryGetValue(key, out value) ? value : 0;
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            T result = default(T);
            ExceptionDispatchInfo captured = null;
            using (var done = new ManualResetEventSlim(false))
            {
                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        captured = ExceptionDispatchInfo.Capture(ex);
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                done.Wait();
            }

            captured?.Throw();
            return result;
        }

        private sealed class CompletionRow
        {
            public int AreaId { get; set; }
            public int SubAreaId { get; set; }
            public int ObjectiveType { get; set; }
            public string Rarity { get; set; }
        }

        private sealed class ReputationRow
        {
            public int AreaId { get; set; }
            public int ReputationXp { get; set; }
        }
    }
}

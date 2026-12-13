using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game;

namespace Stump.Server.WorldServer.Game.Bounties
{
    internal sealed class BountyAchievementSnapshot
    {
        private readonly Dictionary<int, int> m_byArea;
        private readonly Dictionary<int, int> m_bySubArea;
        private readonly Dictionary<int, int> m_byObjectiveType;
        private readonly int[] m_byRarityRank;
        private readonly Dictionary<int, int> m_reputationRankByArea;

        internal BountyAchievementSnapshot(IEnumerable<BountyContractCompletionRecord> completions,
            IEnumerable<BountyZoneReputationRecord> reputations)
        {
            var completionList = (completions ?? Enumerable.Empty<BountyContractCompletionRecord>()).ToList();
            Total = completionList.Count;
            m_byArea = completionList.GroupBy(record => record.AreaId).ToDictionary(group => group.Key, group => group.Count());
            m_bySubArea = completionList.GroupBy(record => record.SubAreaId).ToDictionary(group => group.Key, group => group.Count());
            m_byObjectiveType = completionList.GroupBy(record => record.ObjectiveType).ToDictionary(group => group.Key, group => group.Count());
            m_byRarityRank = new int[4];
            foreach (var record in completionList)
                m_byRarityRank[BountyContractCompletionService.GetRarityRank(record.Rarity)]++;

            m_reputationRankByArea = (reputations ?? Enumerable.Empty<BountyZoneReputationRecord>())
                .GroupBy(record => record.AreaId)
                .ToDictionary(group => group.Key,
                    group => BountyReputationService.GetRankForXp(group.Max(record => record.ReputationXp)));
        }

        public int Total { get; }

        public int CountByArea(int areaId) => GetCount(m_byArea, areaId);
        public int CountByAreas(IEnumerable<int> areaIds)
        {
            return (areaIds ?? Enumerable.Empty<int>())
                .Distinct()
                .Sum(CountByArea);
        }
        public int CountBySubArea(int subAreaId) => GetCount(m_bySubArea, subAreaId);
        public int CountByObjectiveType(int objectiveType) => GetCount(m_byObjectiveType, objectiveType);

        public int CountByMinimumRarity(int minimumRank)
        {
            var safeRank = Math.Max(0, Math.Min(m_byRarityRank.Length - 1, minimumRank));
            return m_byRarityRank.Skip(safeRank).Sum();
        }

        public int GetReputationRank(int areaId) => GetCount(m_reputationRankByArea, areaId);

        private static int GetCount(Dictionary<int, int> values, int key)
        {
            return values.TryGetValue(key, out var value) ? value : 0;
        }
    }

    public static class BountyContractCompletionService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public static void EnsureTable()
        {
            try
            {
                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_contract_completions (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    CharacterId INT NOT NULL,
    ContractSlotId INT NOT NULL,
    SubAreaId INT NOT NULL,
    AreaId INT NOT NULL DEFAULT 0,
    ObjectiveType TINYINT NOT NULL,
    Rarity VARCHAR(16) NOT NULL,
    CompletedAt DATETIME NOT NULL,
    INDEX idx_bounty_completion_character (CharacterId),
    INDEX idx_bounty_completion_character_area (CharacterId, AreaId),
    INDEX idx_bounty_completion_character_type (CharacterId, ObjectiveType),
    INDEX idx_bounty_completion_slot (ContractSlotId),
    INDEX idx_bounty_completion_completed_at (CompletedAt)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));

                DropUniqueContractSlotIndexes();
                EnsureIndex("idx_bounty_completion_slot", "ContractSlotId");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Could not ensure bounty completion table");
            }
        }

        public static bool TryRecordCompletion(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null)
                return false;

            // SOLOFUS: attribute the completion to the contract's destination area
            // (ScopeSubAreaId) so world-scope city board contracts count for the
            // zone they send the player to, not the recruiting city.
            var destinationSubAreaId = contract.EffectiveSubAreaId;
            var areaId = ResolveAreaId(destinationSubAreaId);
            if (areaId <= 0)
            {
                Logger.Warn("[BountyContractCompletionService] Cannot resolve AreaId for SubAreaId={0}, contract {1}",
                    destinationSubAreaId, contract.Id);
            }

            try
            {
                var affected = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                    @"INSERT INTO bounty_contract_completions
                      (CharacterId, ContractSlotId, SubAreaId, AreaId, ObjectiveType, Rarity, CompletedAt)
                      VALUES (@0, @1, @2, @3, @4, @5, UTC_TIMESTAMP())",
                    character.Id,
                    contract.Id,
                    destinationSubAreaId,
                    areaId,
                    contract.ObjectiveType,
                    contract.RarityStr ?? contract.Rarity.ToString().ToUpper()));

                return affected > 0;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyContractCompletionService] Failed to record completion for character {0}, contract {1}",
                    character.Id, contract.Id);
                return false;
            }
        }

        internal static BountyAchievementSnapshot LoadAchievementSnapshot(int characterId)
        {
            if (characterId <= 0)
                return new BountyAchievementSnapshot(null, null);

            return ExecuteDb(() =>
            {
                var database = WorldServer.Instance.DBAccessor.Database;
                var completions = database.Query<BountyContractCompletionRecord>(
                    "SELECT * FROM bounty_contract_completions WHERE CharacterId = @0", characterId).ToList();
                var reputations = database.Query<BountyZoneReputationRecord>(
                    "SELECT * FROM bounty_zone_reputations WHERE CharacterId = @0", characterId).ToList();
                return new BountyAchievementSnapshot(completions, reputations);
            });
        }

        private static void DropUniqueContractSlotIndexes()
        {
            var indexNames = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                .Query<string>(@"
SELECT DISTINCT INDEX_NAME
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_contract_completions'
  AND COLUMN_NAME = 'ContractSlotId'
  AND NON_UNIQUE = 0")
                .ToList());

            foreach (var indexName in indexNames)
            {
                if (string.IsNullOrWhiteSpace(indexName) ||
                    string.Equals(indexName, "PRIMARY", StringComparison.OrdinalIgnoreCase) ||
                    !IsSafeIdentifier(indexName))
                    continue;

                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                    "ALTER TABLE bounty_contract_completions DROP INDEX `" + indexName + "`"));
            }
        }

        private static void EnsureIndex(string indexName, string columnName)
        {
            var exists = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_contract_completions'
  AND INDEX_NAME = @0",
                indexName));

            if (exists > 0)
                return;

            ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                "ALTER TABLE bounty_contract_completions ADD INDEX " + indexName + " (" + columnName + ")"));
        }

        private static bool IsSafeIdentifier(string value)
        {
            return value.All(c => char.IsLetterOrDigit(c) || c == '_');
        }

        public static int CountTotal(int characterId)
        {
            return CountWhere(characterId, null, null);
        }

        public static int CountByArea(int characterId, int areaId)
        {
            return CountWhere(characterId, areaId, null);
        }

        public static int CountByAreas(int characterId, IEnumerable<int> areaIds)
        {
            var ids = (areaIds ?? Enumerable.Empty<int>())
                .Where(areaId => areaId >= 0)
                .Distinct()
                .ToArray();
            if (characterId <= 0 || ids.Length == 0)
                return 0;

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>(
                    "SELECT COUNT(*) FROM bounty_contract_completions WHERE CharacterId = @0 AND AreaId IN (" +
                    string.Join(",", ids) + ")",
                    characterId));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to count bounty completions by region for character {0}", characterId);
                return 0;
            }
        }

        public static int CountBySubArea(int characterId, int subAreaId)
        {
            if (characterId <= 0 || subAreaId <= 0)
                return 0;

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>(
                    @"SELECT COUNT(*)
                      FROM bounty_contract_completions
                      WHERE CharacterId = @0
                        AND SubAreaId = @1",
                    characterId,
                    subAreaId));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to count bounty completions by subarea for character {0}", characterId);
                return 0;
            }
        }

        public static int CountByObjectiveType(int characterId, int objectiveType)
        {
            return CountWhere(characterId, null, objectiveType);
        }

        public static int CountByAreaAndType(int characterId, int areaId, int objectiveType)
        {
            return CountWhere(characterId, areaId, objectiveType);
        }

        internal static Dictionary<int, int> CountByAreaByObjectiveType(int characterId, int areaId)
        {
            if (characterId <= 0 || areaId <= 0)
                return new Dictionary<int, int>();

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<BountyContractCompletionRecord>(
                        "SELECT * FROM bounty_contract_completions WHERE CharacterId = @0 AND AreaId = @1",
                        characterId, areaId)
                    .GroupBy(record => record.ObjectiveType)
                    .ToDictionary(group => group.Key, group => group.Count()));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to count bounty completions by type in area for character {0}", characterId);
                return new Dictionary<int, int>();
            }
        }

        public static int CountByMinimumRarity(int characterId, int minRank)
        {
            if (characterId <= 0)
                return 0;

            var safeMinRank = Math.Max(0, Math.Min(3, minRank));

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>(
                    @"SELECT COUNT(*)
                      FROM bounty_contract_completions
                      WHERE CharacterId = @0
                        AND CASE UPPER(COALESCE(Rarity, 'COMMON'))
                          WHEN 'COMMON' THEN 0
                          WHEN 'RARE' THEN 1
                          WHEN 'EPIC' THEN 2
                          WHEN 'LEGENDARY' THEN 3
                          ELSE 0
                        END >= @1",
                    characterId,
                    safeMinRank));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to count bounty completions by rarity for character {0}", characterId);
                return 0;
            }
        }

        public static int GetRarityRank(string rarity)
        {
            switch ((rarity ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "RARE":
                    return 1;
                case "EPIC":
                    return 2;
                case "LEGENDARY":
                    return 3;
                case "COMMON":
                default:
                    return 0;
            }
        }

        private static int CountWhere(int characterId, int? areaId, int? objectiveType)
        {
            if (characterId <= 0)
                return 0;

            try
            {
                return ExecuteDb(() =>
                {
                    var sql = "SELECT COUNT(*) FROM bounty_contract_completions WHERE CharacterId = @0";
                    var args = new System.Collections.Generic.List<object> { characterId };

                    if (areaId.HasValue)
                    {
                        sql += " AND AreaId = @1";
                        args.Add(areaId.Value);
                    }

                    if (objectiveType.HasValue)
                    {
                        sql += areaId.HasValue ? " AND ObjectiveType = @2" : " AND ObjectiveType = @1";
                        args.Add(objectiveType.Value);
                    }

                    return WorldServer.Instance.DBAccessor.Database.ExecuteScalar<int>(sql, args.ToArray());
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to count bounty completions for character {0}", characterId);
                return 0;
            }
        }

        private static int ResolveAreaId(int subAreaId)
        {
            if (subAreaId <= 0)
                return 0;

            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea?.Area != null)
                return subArea.Area.Id;

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT AreaId FROM world_subareas WHERE Id = @0", subAreaId)
                    .FirstOrDefault());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyContractCompletionService] Failed to resolve area for SubAreaId={0}", subAreaId);
                return 0;
            }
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
    }
}

using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Dungeon;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Manages bounty contract slots for players.
    /// Generates procedural contracts based on zone monsters.
    /// </summary>
    public class BountySlotManager : DataManager<BountySlotManager>
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random Rng = new Random();

        // Configuration constants
        public const int SLOTS_PER_ZONE = 5;
        public const int CONTRACTS_PER_CATEGORY_BOARD = 4;
        public const int CONTRACT_DURATION_HOURS = 2;
        public const int MIN_KILL_COUNT = 5;
        public const int MAX_KILL_COUNT = 20;
        private const int COMPLETIONS_FOR_FREE_REFRESH_RESET = 5;
        internal const int MAX_ABANDONMENTS_PER_RESET = 1;
        private const int ZONE_MILESTONE_INTERVAL = 10;
        private const int HARVEST_MILESTONE_INTERVAL = 10;
        private const int CRAFT_MILESTONE_INTERVAL = 10;
        private const int MAX_BOUNTY_TEAM_COMBATANTS = 4;
        private const int KOLIZEUM_1V1_MODE = 1;
        private const int KOLIZEUM_3V3_MODE = 3;
        private const int GATHERING_CONTRACT_PODS_PERCENT = 30;

        public const int MIN_WAR_BOUNTY_LEVEL = 20;
        public const int INCARNAM_AREA_ID = 45;

        public static bool CanAccessWarBounties(int characterLevel, int areaId)
        {
            return characterLevel >= MIN_WAR_BOUNTY_LEVEL && areaId != INCARNAM_AREA_ID;
        }

        public static bool CanAccessWarBounties(Character character)
        {
            return character != null && CanAccessWarBounties(character.Level, character.Map?.Area?.Id ?? 0);
        }

        // Cache of active slots per character
        private Dictionary<string, List<BountySlotRecord>> _characterSlots;

        private Dictionary<string, object> _slotLocks;

        // Cache of monsters per sub-area and area for faster generation
        private Dictionary<int, List<int>> _subAreaMonstersCache;
        private Dictionary<int, List<int>> _areaMonstersCache;
        private Dictionary<int, int> _subAreaToAreaCache;
        private HashSet<int> _dungeonMapIds;
        private HashSet<int> _dungeonSubAreaIds;
        private Dictionary<int, DungeonRecord> _mapToDungeon;
        private Dictionary<int, List<DungeonRecord>> _subAreaToDungeons;

        // Anti-repetition: last board snapshots keyed by "{characterId}_{subAreaId}"
        private readonly Dictionary<string, LastBoardSnapshot> _lastBoardSnapshots = new Dictionary<string, LastBoardSnapshot>();

        // Penalty factors for anti-repetition
        private const double LAST_BOARD_TARGET_PENALTY = 0.20;   // reduce to 20% (-80%)
        private const int CRAFT_REPAIR_SCORE_GAP = 5;
        private const double CRAFT_TARGET_BAND_RATIO = 0.10d;
        private const double CRAFT_MILESTONE_SET_LEVEL_TOLERANCE_RATIO = 0.25d;
        private const int MIN_CRAFT_BOUNTY_RESULT_LEVEL = 1;
        private const double CRAFT_ZONE_MIN_LEVEL_RATIO = 0.25d;
        private const int CRAFT_RESULT_LEVEL_MARGIN = 20;
        private const int CRAFT_INGREDIENT_LEVEL_MARGIN = 20;
        private const int CRAFT_RELAXED_INGREDIENT_LEVEL_MARGIN = 40;
        private const int BASE_JOB_CRAFT_LEVEL = 200;
        private const int MIN_CRAFT_JOB_VARIETY = 4;

        internal struct BountySubAreaLevel
        {
            public BountySubAreaLevel(int subAreaId, int level)
            {
                SubAreaId = subAreaId;
                Level = level;
            }

            public int SubAreaId { get; }
            public int Level { get; }
        }

        internal struct CraftTargetCandidate
        {
            public CraftTargetCandidate(int itemId, int resultLevel, int jobLevel, int jobId = 0,
                int maxIngredientLevel = 0)
            {
                ItemId = itemId;
                ResultLevel = resultLevel;
                JobLevel = jobLevel;
                JobId = jobId;
                MaxIngredientLevel = maxIngredientLevel;
            }

            public int ItemId { get; }
            public int ResultLevel { get; }
            public int JobLevel { get; }
            public int JobId { get; }
            public int MaxIngredientLevel { get; }
        }

        internal struct CraftMilestoneSetCandidate
        {
            public CraftMilestoneSetCandidate(int itemSetId, int averageLevel,
                IEnumerable<CraftTargetCandidate> targets, string name = null)
            {
                ItemSetId = itemSetId;
                AverageLevel = averageLevel;
                Targets = targets == null ? new List<CraftTargetCandidate>() : targets.ToList();
                Name = name;
            }

            public int ItemSetId { get; }
            public int AverageLevel { get; }
            public List<CraftTargetCandidate> Targets { get; }
            public string Name { get; }
        }

        /// <summary>
        /// Stores the objectives and targets from the last generated board
        /// for anti-repetition weight reduction across refreshes.
        /// </summary>
        private class LastBoardSnapshot
        {
            public List<BountyObjectiveType> ObjectiveTypes = new List<BountyObjectiveType>();
            public HashSet<int> MonsterIds = new HashSet<int>();
            public HashSet<int> ResourceItemIds = new HashSet<int>();
            public HashSet<int> ResourceJobIds = new HashSet<int>();
            public HashSet<int> CraftItemIds = new HashSet<int>();
            public HashSet<int> CraftJobIds = new HashSet<int>();
            public int DungeonId;
            public DateTime GeneratedAt = DateTime.UtcNow;
        }

        /// <summary>
        /// Encapsulates integer weights for rolling BountyObjectiveType.
        /// Supports penalty application and exclusion of specific types.
        /// </summary>
        private struct ObjectiveWeights
        {
            public int DefeatMonsters;
            public int HarvestItems;
            public int CraftItems;
            public int DefeatDungeon;

            public int Total => DefeatMonsters + HarvestItems + CraftItems + DefeatDungeon;

            public BountyObjectiveType Roll(Random rng)
            {
                if (Total <= 0)
                    return BountyObjectiveType.DefeatMonsters;

                var roll = rng.Next(Total);
                if (roll < DefeatMonsters) return BountyObjectiveType.DefeatMonsters;
                roll -= DefeatMonsters;
                if (roll < HarvestItems) return BountyObjectiveType.HarvestItems;
                roll -= HarvestItems;
                if (roll < CraftItems) return BountyObjectiveType.CraftItems;
                return BountyObjectiveType.DefeatDungeon;
            }

            public void ExcludeType(BountyObjectiveType type)
            {
                switch (type)
                {
                    case BountyObjectiveType.DefeatMonsters: DefeatMonsters = 0; break;
                    case BountyObjectiveType.HarvestItems: HarvestItems = 0; break;
                    case BountyObjectiveType.CraftItems: CraftItems = 0; break;
                    case BountyObjectiveType.DefeatDungeon: DefeatDungeon = 0; break;
                }
            }
        }

        [Initialization(InitializationPass.Eighth)]
        public override void Initialize()
        {
            Logger.Info("[BountySlotManager] Initializing...");
            _characterSlots = new Dictionary<string, List<BountySlotRecord>>();
            _slotLocks = new Dictionary<string, object>();
            _subAreaMonstersCache = new Dictionary<int, List<int>>();
            _areaMonstersCache = new Dictionary<int, List<int>>();
            _subAreaToAreaCache = new Dictionary<int, int>();
            _dungeonMapIds = BuildDungeonMapIds();
            _dungeonSubAreaIds = BuildDungeonSubAreaIds(_dungeonMapIds);

            // Build dungeon lookups for dungeon bounty contracts
            BuildDungeonLookups();

            EnsureRefreshStateTable();
            EnsureBountySlotRuntimeColumns();
            BountyContractCompletionService.EnsureTable();
            BountyCycleService.EnsureTable();
            BountyHuntingSeriesService.EnsureTable();
            BountyReputationService.EnsureTable();
            BountyPvpTargetManager.EnsureTable();
            BountyAmbushService.EnsureTable();

            // Pre-cache monster spawns per sub-area and area
            BuildMonstersCache();

            // Schedule global cleanup every 30 minutes
            WorldServer.Instance.IOTaskPool.CallPeriodically(30 * 60 * 1000, CleanupGlobalExpiredSlots);
            WorldServer.Instance.IOTaskPool.CallPeriodically(30 * 60 * 1000, CleanupStaleLastBoardSnapshots);

            Logger.Info("[BountySlotManager] Initialized. {0} areas with monsters cached.", _areaMonstersCache.Count);
        }

        private void EnsureRefreshStateTable()
        {
            ExecuteDb(() => Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_refresh_states (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    CharacterId INT NOT NULL,
    SubAreaId INT NOT NULL,
    RefreshCountSinceReset INT NOT NULL DEFAULT 0,
    CompletedCountSinceReset INT NOT NULL DEFAULT 0,
    AbandonCountSinceReset INT NOT NULL DEFAULT 0,
    UpdatedAt DATETIME NOT NULL,
    UNIQUE KEY uniq_bounty_refresh_state (CharacterId, SubAreaId),
    INDEX idx_character (CharacterId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));

            var abandonmentColumnCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_refresh_states'
  AND COLUMN_NAME = 'AbandonCountSinceReset'").FirstOrDefault());

            if (abandonmentColumnCount == 0)
                ExecuteDb(() => Database.Execute(
                    "ALTER TABLE bounty_refresh_states ADD COLUMN AbandonCountSinceReset INT NOT NULL DEFAULT 0 AFTER CompletedCountSinceReset"));
        }

        private void EnsureBountySlotRuntimeColumns()
        {
            try
            {
                var contractKindCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND COLUMN_NAME = 'ContractKind'").FirstOrDefault());

                if (contractKindCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN ContractKind VARCHAR(50) NOT NULL DEFAULT 'STANDARD' AFTER Rarity"));

                var boardModeCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND COLUMN_NAME = 'BoardMode'").FirstOrDefault());

                if (boardModeCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN BoardMode VARCHAR(20) NULL AFTER ContractKind"));

                var boardModeKeyCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND COLUMN_NAME = 'BoardModeKey'").FirstOrDefault());

                if (boardModeKeyCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN BoardModeKey VARCHAR(20) " +
                        "GENERATED ALWAYS AS (IFNULL(NULLIF(BoardMode, ''), 'LEGACY')) STORED AFTER BoardMode"));

                var legacySlotIndexCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND INDEX_NAME = 'uniq_bounty_slot'
  AND COLUMN_NAME <> 'BoardModeKey'").FirstOrDefault());

                var modeSlotIndexCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND INDEX_NAME = 'uniq_bounty_slot'
  AND COLUMN_NAME = 'BoardModeKey'").FirstOrDefault());

                if (legacySlotIndexCount > 0 && modeSlotIndexCount == 0)
                    ExecuteDb(() => Database.Execute("ALTER TABLE bounty_slots DROP INDEX uniq_bounty_slot"));

                if (modeSlotIndexCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD UNIQUE KEY uniq_bounty_slot (CharacterId, SubAreaId, BoardModeKey, Slot)"));

                var scopeSubAreaCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND COLUMN_NAME = 'ScopeSubAreaId'").FirstOrDefault());

                if (scopeSubAreaCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN ScopeSubAreaId INT NOT NULL DEFAULT 0 AFTER TreasureItemId"));

                var effectiveLevelCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_slots'
  AND COLUMN_NAME = 'EffectiveZoneLevel'").FirstOrDefault());

                if (effectiveLevelCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN EffectiveZoneLevel INT NOT NULL DEFAULT 0 AFTER ScopeSubAreaId"));

                var cycleRouteCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bounty_slots' AND COLUMN_NAME = 'CycleRoute'").FirstOrDefault());
                if (cycleRouteCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN CycleRoute VARCHAR(64) NULL AFTER EffectiveZoneLevel"));

                var cycleCheckpointCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bounty_slots' AND COLUMN_NAME = 'CycleCheckpoint'").FirstOrDefault());
                if (cycleCheckpointCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN CycleCheckpoint TINYINT NOT NULL DEFAULT 0 AFTER CycleRoute"));

                var seriesBatchCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bounty_slots' AND COLUMN_NAME = 'SeriesBatch'").FirstOrDefault());
                if (seriesBatchCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN SeriesBatch TINYINT NOT NULL DEFAULT 0 AFTER CycleCheckpoint"));

                var treasureRewardGrantedCount = ExecuteDb(() => Database.Query<int>(@"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bounty_slots' AND COLUMN_NAME = 'TreasureRewardGranted'").FirstOrDefault());
                if (treasureRewardGrantedCount == 0)
                    ExecuteDb(() => Database.Execute(
                        "ALTER TABLE bounty_slots ADD COLUMN TreasureRewardGranted TINYINT(1) NOT NULL DEFAULT 1 AFTER TreasureItemId"));

                ExecuteDb(() => Database.Execute(
                    "UPDATE bounty_slots SET ContractKind = 'STANDARD' WHERE ContractKind <> 'STANDARD'"));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountySlotManager] Could not ensure bounty_slots runtime columns");
            }
        }

        /// <summary>
        /// Cleanup expired slots for a specific character (called at login)
        /// Only keeps COMPLETED slots for a short while, deletes others if expired.
        /// </summary>
        public void CleanupCharacterSlots(int characterId)
        {
            try
            {
                // Delete slots that are EXPIRED or AVAILABLE but past their expiry date
                // We keep COMPLETED slots until the zone is fully cleared (handled by CheckAndRefreshZone)
                var deletedCount = ExecuteDb(() => Database.Execute(
                    "DELETE FROM bounty_slots WHERE CharacterId = @0 AND ExpiresAt < NOW() AND Status NOT IN ('COMPLETED', 'ACTIVE') AND (CycleRoute IS NULL OR CycleRoute NOT IN ('HUNTING_SERIES', 'HUNTING_SERIES_FINAL'))",
                    characterId));

                if (deletedCount > 0)
                {
                    InvalidateCacheForCharacter(characterId);
                    Logger.Debug("[BountySlotManager] Cleaned up {0} expired slots for character {1}", deletedCount, characterId);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountySlotManager] Error during character cleanup for {0}", characterId);
            }
        }

        public void CleanupCharacterSlots(Character character)
        {
            if (character == null)
                return;

            CleanupCharacterSlots(character.Id);
            RetireHarvestContracts(character);
        }

        internal static bool IsRetiredHarvestSlot(BountySlotRecord slot)
        {
            return slot != null &&
                   (slot.ObjectiveTypeEnum == BountyObjectiveType.HarvestItems ||
                    slot.BoardMode == BountyBoardMode.Gathering);
        }

        public int RetireHarvestContracts(Character character)
        {
            if (character == null)
                return 0;

            List<BountySlotRecord> harvestSlots;
            try
            {
                harvestSlots = ExecuteDb(() => Database.Query<BountySlotRecord>(
                    "SELECT * FROM bounty_slots WHERE CharacterId = @0 AND (ObjectiveType = 1 OR BoardMode = 'GATHERING')",
                    character.Id).ToList());
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountySlotManager] Failed to load harvest contracts for retirement CharacterId={0}", character.Id);
                return 0;
            }

            if (harvestSlots.Count == 0)
                return 0;

            foreach (var slot in harvestSlots)
            {
                if (slot.Status == BountySlotStatus.Active)
                    BountyQuestBridge.ReleaseSessionIds(character.Client, slot);
            }

            var retiredIds = harvestSlots.Select(slot => slot.Id).ToArray();
            var placeholders = string.Join(",", retiredIds);
            ExecuteDb(() => Database.Execute(
                "DELETE FROM bounty_slots WHERE CharacterId = @0 AND Id IN (" + placeholders + ")",
                character.Id));

            InvalidateCacheForCharacter(character.Id);
            Logger.Info("[BountySlotManager] Retired {0} harvest bounty slot(s) for character {1}",
                harvestSlots.Count, character.Name);
            return harvestSlots.Count;
        }

        /// <summary>
        /// Global cleanup task for inactive players
        /// </summary>
        private void CleanupGlobalExpiredSlots()
        {
            try
            {
                // Delete everything expired more than 24h ago (safe margin for active sessions)
                var deletedCount = ExecuteDb(() => Database.Execute(
                    "DELETE FROM bounty_slots WHERE ExpiresAt < DATE_SUB(NOW(), INTERVAL 1 DAY) AND Status != 'ACTIVE' AND (CycleRoute IS NULL OR CycleRoute NOT IN ('HUNTING_SERIES', 'HUNTING_SERIES_FINAL'))"));

                if (deletedCount > 0)
                    Logger.Info("[BountySlotManager] Global cleanup: {0} old bounty records purged.", deletedCount);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountySlotManager] Error during global bounty cleanup");
            }
        }

        /// <summary>
        /// Build cache of monsters per sub-area and area
        /// </summary>
        private void BuildMonstersCache()
        {
            var spawns = MonsterManager.Instance.GetMonsterSpawns();
            foreach (var spawn in spawns)
            {
                if (spawn.IsDisabled) continue;
                if (IsDungeonMapSpawn(spawn.MapId) || IsDungeonSubAreaSpawn(spawn.SubAreaId)) continue;
                if (!spawn.SubAreaId.HasValue || spawn.SubAreaId.Value <= 0) continue;
                if (!IsBountyEligibleMonster(spawn.MonsterId)) continue;

                var subAreaId = spawn.SubAreaId.Value;
                if (!spawn.MapId.HasValue && !HasOpenWorldSpawnableMap(subAreaId))
                    continue;

                AddMonsterToCache(_subAreaMonstersCache, subAreaId, spawn.MonsterId);

                var areaId = GetAreaIdFromSubArea(subAreaId);
                if (areaId > 0)
                    AddMonsterToCache(_areaMonstersCache, areaId, spawn.MonsterId);
            }
        }

        private static void AddMonsterToCache(Dictionary<int, List<int>> cache, int key, int monsterId)
        {
            if (!cache.TryGetValue(key, out var monsters))
            {
                monsters = new List<int>();
                cache[key] = monsters;
            }

            if (!monsters.Contains(monsterId))
                monsters.Add(monsterId);
        }

        private static bool IsBountyEligibleMonster(int monsterId)
        {
            var template = MonsterManager.Instance.GetTemplate(monsterId);
            if (template == null)
                return false;

            return IsBountyEligibleRace(template.RaceId, template.IsBoss, template.IsMiniBoss);
        }

        internal static bool IsBountyEligibleRace(int raceId, bool isBoss, bool isMiniBoss)
        {
            if (isBoss || isMiniBoss)
                return false;

            if (raceId == (int)MonsterRaceIdEnum.Archmonsters)
                return false;

            if (raceId == (int)MonsterRaceIdEnum.ClassSummonings)
                return false;

            return true;
        }

        private bool IsDungeonMapSpawn(int? mapId)
        {
            if (!mapId.HasValue)
                return false;

            if (_dungeonMapIds == null || _dungeonMapIds.Count == 0)
                return false;

            return _dungeonMapIds.Contains(mapId.Value);
        }

        private bool IsDungeonSubAreaSpawn(int? subAreaId)
        {
            if (!subAreaId.HasValue)
                return false;

            if (_dungeonSubAreaIds == null || _dungeonSubAreaIds.Count == 0)
                return false;

            return _dungeonSubAreaIds.Contains(subAreaId.Value);
        }

        private HashSet<int> BuildDungeonMapIds()
        {
            var mapIds = new HashSet<int>();
            var dungeons = ExecuteDb(() => Database.Query<DungeonRecord>(DungeonRelator.FetchQuery).ToList());

            foreach (var dungeon in dungeons)
            {
                if (dungeon.MapIds == null)
                    continue;

                foreach (var mapId in dungeon.MapIds)
                    mapIds.Add(mapId);
            }

            return mapIds;
        }

        private HashSet<int> BuildDungeonSubAreaIds(HashSet<int> dungeonMapIds)
        {
            var subAreaIds = new HashSet<int>();
            if (dungeonMapIds == null || dungeonMapIds.Count == 0)
                return subAreaIds;

            var subAreas = ExecuteDb(() => Database.Query<SubAreaRecord>(SubAreaRecordRelator.FetchQuery).ToList());
            foreach (var subArea in subAreas)
            {
                if (!HasOpenWorldSpawnableMap(subArea.Id))
                    subAreaIds.Add(subArea.Id);
            }

            return subAreaIds;
        }

        private void BuildDungeonLookups()
        {
            _mapToDungeon = new Dictionary<int, DungeonRecord>();
            _subAreaToDungeons = new Dictionary<int, List<DungeonRecord>>();

            var dungeons = ExecuteDb(() => Database.Query<DungeonRecord>(DungeonRelator.FetchQuery).ToList());

            foreach (var dungeon in dungeons)
            {
                if (dungeon.MapIds != null)
                {
                    foreach (var mapId in dungeon.MapIds)
                    {
                        if (!_mapToDungeon.ContainsKey(mapId))
                            _mapToDungeon[mapId] = dungeon;
                    }
                }

                var entranceMap = World.Instance.GetMap(dungeon.EntranceMapId);
                if (entranceMap?.SubArea != null)
                {
                    var subAreaId = entranceMap.SubArea.Id;
                    if (!_subAreaToDungeons.TryGetValue(subAreaId, out var list))
                    {
                        list = new List<DungeonRecord>();
                        _subAreaToDungeons[subAreaId] = list;
                    }
                    list.Add(dungeon);
                }
            }
        }

        public bool HasDungeonInZone(int subAreaId, int scopeSubAreaId = 0)
        {
            return GetDungeonsForBountyZone(subAreaId, scopeSubAreaId).Count > 0;
        }

        public DungeonRecord GetDungeonForSubArea(int subAreaId, int scopeSubAreaId = 0)
        {
            var dungeons = GetDungeonsForBountyZone(subAreaId, scopeSubAreaId);
            if (dungeons.Count == 0)
                return null;

            var subArea = World.Instance.GetSubArea(scopeSubAreaId > 0 ? scopeSubAreaId : subAreaId);
            var zoneLevel = (int)(subArea?.Record?.Level ?? 50);

            return dungeons.OrderBy(d => Math.Abs(d.OptimalPlayerLevel - zoneLevel)).First();
        }

        private List<DungeonRecord> GetDungeonsForBountyZone(int subAreaId, int scopeSubAreaId = 0)
        {
            if (_subAreaToDungeons == null || _subAreaToDungeons.Count == 0)
                return new List<DungeonRecord>();

            var zoneSubAreaIds = scopeSubAreaId > 0
                ? GetBountyZoneSubAreaIdsAtOrBelowScopeLevel(subAreaId, scopeSubAreaId)
                : GetBountyZoneSubAreaIds(subAreaId);
            return zoneSubAreaIds
                .SelectMany(id => _subAreaToDungeons.TryGetValue(id, out var dungeons)
                    ? dungeons
                    : Enumerable.Empty<DungeonRecord>())
                .GroupBy(dungeon => dungeon.Id)
                .Select(group => group.First())
                .ToList();
        }

        public DungeonRecord GetDungeonByMapId(int mapId)
        {
            if (_mapToDungeon == null)
                return null;
            _mapToDungeon.TryGetValue(mapId, out var dungeon);
            return dungeon;
        }

        public List<DungeonRecord> GetAllDungeons()
        {
            return _subAreaToDungeons?.Values.SelectMany(d => d).Distinct().ToList()
                   ?? new List<DungeonRecord>();
        }

        public List<int> GetAvailableBountyZoneSubAreaIds()
        {
            var result = new HashSet<int>();

            if (_areaMonstersCache != null)
            {
                foreach (var areaId in _areaMonstersCache.Keys)
                {
                    var area = World.Instance.GetArea(areaId);
                    var subAreaId = area?.SubAreas
                        .Select(entry => entry.Id)
                        .Where(id => id > 0)
                        .OrderBy(id => id)
                        .FirstOrDefault() ?? 0;

                    if (subAreaId > 0)
                        result.Add(ResolveBountyZoneSubAreaId(subAreaId));
                }
            }

            if (_subAreaToDungeons != null)
            {
                foreach (var subAreaId in _subAreaToDungeons.Keys.Where(id => id > 0))
                    result.Add(ResolveBountyZoneSubAreaId(subAreaId));
            }

            return result
                .Select(ResolveBountyZoneSubAreaId)
                .Where(id => id > 0)
                .Distinct()
                .OrderBy(id => World.Instance.GetSubArea(id)?.Area?.Name ?? string.Empty)
                .ThenBy(id => World.Instance.GetSubArea(id)?.Record?.Name ?? string.Empty)
                .ToList();
        }

        private bool HasOpenWorldSpawnableMap(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return false;

            return subArea.Maps.Any(map =>
                !_dungeonMapIds.Contains(map.Id) &&
                map.Outdoor &&
                !map.Record.SpawnDisabled);
        }

        private int GetAreaIdFromSubArea(int subAreaId)
        {
            if (_subAreaToAreaCache.TryGetValue(subAreaId, out var areaId))
                return areaId;

            var subArea = World.Instance.GetSubArea(subAreaId);
            areaId = subArea?.Area?.Id ?? 0;
            _subAreaToAreaCache[subAreaId] = areaId;

            return areaId;
        }

        private int ResolveBountyZoneSubAreaId(int subAreaId)
        {
            if (subAreaId <= 0)
                return subAreaId;

            var subArea = World.Instance.GetSubArea(subAreaId);
            var canonicalSubAreaId = subArea?.Area?.SubAreas
                .Select(entry => entry.Id)
                .Where(id => id > 0)
                .OrderBy(id => id)
                .FirstOrDefault() ?? 0;

            return canonicalSubAreaId > 0 ? canonicalSubAreaId : subAreaId;
        }

        private int ResolveBountyPoolSubAreaId(int zoneSubAreaId, Character character)
        {
            var currentSubAreaId = character?.Map?.SubArea?.Id ?? 0;
            if (currentSubAreaId <= 0)
                return zoneSubAreaId;

            var zoneAreaId = GetAreaIdFromSubArea(zoneSubAreaId);
            var currentAreaId = GetAreaIdFromSubArea(currentSubAreaId);
            if (zoneAreaId <= 0 || zoneAreaId != currentAreaId)
                return zoneSubAreaId;

            var maxAdventurerSlots = AdventurerSlotManager.GetMaxAdventurersForLevel(character.Level);
            var eligibleZoneLevel = ResolveEligibleBountyZoneLevel(character.Level, maxAdventurerSlots);
            return ResolveEffectiveBountyScopeSubAreaId(zoneSubAreaId, currentSubAreaId, eligibleZoneLevel);
        }

        private List<int> GetBountyZoneSubAreaIds(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            var ids = subArea?.Area?.SubAreas
                .Select(entry => entry.Id)
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            return ids != null && ids.Count > 0 ? ids : new List<int> { subAreaId };
        }

        private List<int> GetBountyZoneSubAreaIdsAtOrBelowScopeLevel(int subAreaId, int scopeSubAreaId,
            int maxEligibleLevel = 0)
        {
            var ids = GetBountyZoneSubAreaIds(subAreaId);
            var candidates = ids
                .Select(id => new BountySubAreaLevel(id, GetSubAreaLevel(id)))
                .ToList();

            var filtered = FilterSubAreaIdsAtOrBelowScopeLevel(candidates, scopeSubAreaId, maxEligibleLevel);
            return filtered.Count > 0 ? filtered : ids;
        }

        internal static List<int> FilterSubAreaIdsAtOrBelowScopeLevel(IEnumerable<BountySubAreaLevel> candidates,
            int scopeSubAreaId, int maxEligibleLevel = 0)
        {
            if (candidates == null)
                return new List<int>();

            var entries = candidates
                .Where(candidate => candidate.SubAreaId > 0)
                .ToList();
            if (entries.Count == 0)
                return new List<int>();

            var scope = entries.FirstOrDefault(candidate => candidate.SubAreaId == scopeSubAreaId);
            if (scope.SubAreaId <= 0 || scope.Level <= 0)
                return entries.Select(candidate => candidate.SubAreaId).ToList();

            // Le cap est le MAX entre scope.Level et maxEligibleLevel, pas le MIN.
            // Avant : maxLevel = min(scope.Level, maxEligibleLevel).
            // Le bug : si le joueur est sur une sub-area de bas niveau (scope.Level bas)
            // mais éligible pour du haut niveau (maxEligibleLevel haut), le min plafonnait
            // au niveau bas. Il faut plafonner au niveau HAUT pour permettre au joueur
            // d'accéder à des sub-areas plus élevées que sa position actuelle.
            // Si maxEligibleLevel n'est pas spécifié, on utilise scope.Level.
            var maxLevel = maxEligibleLevel > 0
                ? Math.Max(1, maxEligibleLevel)
                : Math.Max(1, scope.Level);

            return entries
                .Where(candidate => Math.Max(1, candidate.Level) <= maxLevel)
                .Select(candidate => candidate.SubAreaId)
                .ToList();
        }

        private const int WORLD_SCOPE_BRACKET_SIZE = 20;

        internal static int ResolveBountyLevelBracketMin(int level)
        {
            var safeLevel = Math.Max(1, Math.Min(200, level));
            return ((safeLevel - 1) / WORLD_SCOPE_BRACKET_SIZE) * WORLD_SCOPE_BRACKET_SIZE + 1;
        }

        internal static List<int> FilterSubAreaIdsInWorldScopeBand(
            IEnumerable<BountySubAreaLevel> candidates, int characterLevel, int maxEligibleLevel,
            int maxDownwardBrackets = 1)
        {
            if (candidates == null)
                return new List<int>();

            var entries = candidates
                .Where(candidate => candidate.SubAreaId > 0)
                .ToList();
            if (entries.Count == 0)
                return new List<int>();

            var bracketMin = ResolveBountyLevelBracketMin(characterLevel);
            var ceiling = maxEligibleLevel > 0
                ? Math.Max(1, maxEligibleLevel)
                : bracketMin + WORLD_SCOPE_BRACKET_SIZE - 1;

            for (var widenedBrackets = 0; widenedBrackets <= Math.Max(0, maxDownwardBrackets); widenedBrackets++)
            {
                var floor = Math.Max(1, bracketMin - widenedBrackets * WORLD_SCOPE_BRACKET_SIZE);
                var band = entries
                    .Where(candidate =>
                    {
                        var level = Math.Max(1, candidate.Level);
                        return level >= floor && level <= ceiling;
                    })
                    .Select(candidate => candidate.SubAreaId)
                    .ToList();

                if (band.Count > 0)
                    return band;
            }

            return new List<int>();
        }

        private int ResolveEffectiveBountyScopeSubAreaId(int zoneSubAreaId, int currentSubAreaId, int eligibleZoneLevel)
        {
            if (currentSubAreaId <= 0 || eligibleZoneLevel <= 0)
                return currentSubAreaId > 0 ? currentSubAreaId : zoneSubAreaId;

            // IMPORTANT : ne PAS cap par la sub-area actuelle.
            // Avant : var maxLevel = Math.Min(currentLevel, eligibleZoneLevel);
            // Le bug : un perso HL sur la sub-area la plus basse d'une zone HL voyait
            // sa portée capée à cette sub-area basse, donc des monstres de bas niveau.
            // Maintenant : on utilise directement eligibleZoneLevel (calculé depuis le niveau
            // du perso + bonus équipe), ce qui permet de remonter jusqu'à la sub-area la
            // plus haute accessible dans la zone.
            var maxLevel = eligibleZoneLevel;
            var candidates = GetBountyZoneSubAreaIds(zoneSubAreaId)
                .Select(id => new BountySubAreaLevel(id, GetSubAreaLevel(id)))
                .Where(candidate => candidate.SubAreaId > 0 && candidate.Level > 0)
                .ToList();

            var scopedIds = new HashSet<int>(
                FilterSubAreaIdsAtOrBelowScopeLevel(candidates, currentSubAreaId, maxLevel));
            if (scopedIds.Count == 0)
                return currentSubAreaId;

            return candidates
                .Where(candidate => scopedIds.Contains(candidate.SubAreaId))
                .OrderByDescending(candidate => candidate.Level)
                .ThenBy(candidate => candidate.SubAreaId)
                .Select(candidate => candidate.SubAreaId)
                .FirstOrDefault();
        }

        internal static int ResolveEligibleBountyZoneLevel(int characterLevel, int maxAdventurerSlots)
        {
            // Niveau éligible = niveau du perso × multiplicateur d'équipe.
            // On suppose TOUJOURS une équipe complète (4 combattants) sans dépendre
            // des slots de adventurer réellement débloqués. Cela évite de forcer le
            // joueur à avoir des adventurers pour voir des contrats adaptés.
            // Le paramètre maxAdventurerSlots est conservé pour la signature mais ignoré.
            _ = maxAdventurerSlots;
            var safeCharacterLevel = Math.Max(1, Math.Min(200, characterLevel));
            var teamMultiplier = ResolveBountyTeamMultiplier(MAX_BOUNTY_TEAM_COMBATANTS);
            var eligibleLevel = (int)Math.Floor(safeCharacterLevel * teamMultiplier + 0.0001d);

            return Math.Max(1, Math.Min(200, eligibleLevel));
        }

        private static double ResolveBountyTeamMultiplier(int combatants)
        {
            // Multiplicateur dégressif : 1.0x solo, 1.5x duo, 1.75x trio, 2.0x quad.
            if (combatants >= MAX_BOUNTY_TEAM_COMBATANTS)
                return 2.0d;
            if (combatants == 3)
                return 1.75d;
            if (combatants == 2)
                return 1.5d;

            return 1.0d;
        }

        private static int GetSubAreaLevel(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            return Math.Max(1, (int)(subArea?.Record?.Level ?? 1));
        }

        /// <summary>
        /// Get monsters available in a zone. When a scope sub-area is provided, the pool is
        /// limited to the current sub-area level and lower sub-areas in the same area.
        /// </summary>
        public List<int> GetMonstersInZone(int subAreaId, int scopeSubAreaId = 0)
        {
            if (scopeSubAreaId > 0)
            {
                return GetEligibleMonsterSubAreasInZone(subAreaId, scopeSubAreaId)
                    .SelectMany(GetMonstersInSubArea)
                    .Distinct()
                    .ToList();
            }

            var areaId = GetAreaIdFromSubArea(subAreaId);
            if (areaId > 0 && _areaMonstersCache.TryGetValue(areaId, out var areaMonsters))
                return areaMonsters;

            return _subAreaMonstersCache.TryGetValue(subAreaId, out var subAreaMonsters)
                ? subAreaMonsters
                : new List<int>();
        }

        private List<int> GetMonstersInSubArea(int subAreaId)
        {
            return _subAreaMonstersCache.TryGetValue(subAreaId, out var subAreaMonsters)
                ? subAreaMonsters
                : new List<int>();
        }

        private List<int> GetEligibleMonsterSubAreasInZone(int subAreaId, int scopeSubAreaId = 0)
        {
            var currentSubArea = World.Instance.GetSubArea(subAreaId);
            var allowedSubAreaIds = scopeSubAreaId > 0
                ? new HashSet<int>(GetBountyZoneSubAreaIdsAtOrBelowScopeLevel(subAreaId, scopeSubAreaId))
                : null;
            var areaSubAreas = currentSubArea?.Area?.SubAreas != null
                ? currentSubArea.Area.SubAreas
                    .Select(entry => entry.Id)
                    .Where(id => id > 0
                        && (allowedSubAreaIds == null || allowedSubAreaIds.Contains(id))
                        && _subAreaMonstersCache.ContainsKey(id)
                        && _subAreaMonstersCache[id].Count > 0)
                    .Distinct()
                    .ToList()
                : null;

            if (areaSubAreas != null && areaSubAreas.Count > 0)
                return areaSubAreas;

            var ownMonsters = GetMonstersInSubArea(subAreaId);
            return ownMonsters.Count > 0
                ? new List<int> { subAreaId }
                : new List<int>();
        }

        private List<int> SelectMonsterBountySubAreas(int subAreaId, BountyRarity rarity, int targetCount,
            int scopeSubAreaId = 0)
        {
            var candidates = GetEligibleMonsterSubAreasInZone(subAreaId, scopeSubAreaId)
                .OrderByDescending(id => GetMonstersInSubArea(id).Count >= targetCount)
                .ThenBy(id => Rng.Next())
                .ToList();

            if (candidates.Count == 0)
                return new List<int>();

            var maxSubAreaCount = rarity == BountyRarity.Epic ? 2 : 1;
            return candidates.Take(Math.Min(maxSubAreaCount, candidates.Count)).ToList();
        }

        internal static List<int> SelectMonsterFamilyPool(IEnumerable<int> monsterIds, Func<int, int> resolveFamilyId,
            int targetCount, Random rng = null)
        {
            if (monsterIds == null)
                return new List<int>();

            var distinctMonsters = monsterIds
                .Where(id => id > 0)
                .Distinct()
                .ToList();
            if (distinctMonsters.Count == 0)
                return new List<int>();

            var resolver = resolveFamilyId ?? (_ => 0);
            var random = rng ?? Rng;
            var desiredCount = Math.Max(1, targetCount);

            var familyPools = distinctMonsters
                .GroupBy(id =>
                {
                    var familyId = resolver(id);
                    return familyId > 0 ? familyId : -id;
                })
                .Select(group => group.ToList())
                .ToList();

            var eligibleFamilyPools = familyPools
                .Where(group => group.Count >= desiredCount)
                .ToList();

            if (eligibleFamilyPools.Count > 0)
                return eligibleFamilyPools[random.Next(eligibleFamilyPools.Count)];

            return familyPools
                .OrderByDescending(group => group.Count)
                .ThenBy(_ => random.Next())
                .FirstOrDefault() ?? new List<int>();
        }

        private int ResolveMonsterFamilyId(int monsterId)
        {
            return MonsterManager.Instance.GetTemplate(monsterId)?.RaceId ?? 0;
        }

        private string GetContractScopeLabel(IEnumerable<int> subAreaIds)
        {
            if (subAreaIds == null)
                return string.Empty;

            var names = subAreaIds
                .Distinct()
                .Select(GetSubAreaDisplayName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();

            if (names.Count == 0)
                return string.Empty;

            return $"({string.Join(" / ", names)})";
        }

        internal static string GetBountyZoneScopeLabel(int subAreaId)
        {
            try
            {
                var subArea = World.Instance.GetSubArea(subAreaId);
                var name = subArea?.Area?.Name ?? subArea?.Record?.Name;
                return string.IsNullOrWhiteSpace(name) ? string.Empty : $"({name})";
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Get all active bounty slots for a character in a specific zone
        /// </summary>
        public List<BountySlotRecord> GetSlotsForZone(Character character, int subAreaId)
        {
            return GetSlotsForZone(character, subAreaId, null);
        }

        public List<BountySlotRecord> GetSlotsForZone(Character character, int subAreaId, BountyBoardMode? boardMode)
        {
            if (boardMode == BountyBoardMode.Hunting)
            {
                var huntingSlots = GetHuntingSeriesSlotsForZone(character, subAreaId);
                RetryPendingTreasureRewards(character, huntingSlots);
                return huntingSlots;
            }

            RetireHarvestContracts(character);

            if (boardMode == BountyBoardMode.Gathering)
                return new List<BountySlotRecord>();

            if (boardMode == BountyBoardMode.PvP && !CanAccessWarBounties(character))
                return new List<BountySlotRecord>();

            // SOLOFUS: world-scope boards store slots under their own sub-area.
            var zoneSubAreaId = ResolveBoardZoneSubAreaId(subAreaId);
            var slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);

            if (boardMode.HasValue && slots.Count > 0 && !HasVisibleBoard(slots))
            {
                ExecuteDb(() => Database.Execute(
                    "DELETE FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND Status <> 'ACTIVE' AND " + BuildBoardModeWhereClause(boardMode),
                    character.Id,
                    zoneSubAreaId));
                InvalidateCache(character.Id, zoneSubAreaId);
                slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
            }

            // Check for slots that need refresh:
            // - Time expired (IsExpired) and not completed
            // - Status mismatch: marked as Expired but time not expired (DB inconsistency fix)
            if (slots.Any(s => (s.IsExpired && s.Status != BountySlotStatus.Completed) || 
                               (s.Status == BountySlotStatus.Expired && !s.IsExpired)))
            {
                RefreshExpiredSlots(character.Id, zoneSubAreaId, slots);
                slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
            }

            // A completed contract with an undelivered treasure must remain
            // visible and retryable; never let a board refresh replace it first.
            RetryPendingTreasureRewards(character, slots);
            if (HasPendingTreasureReward(slots))
                return slots;

            if (HasCompletedBoard(slots.Count(s => s.Status == BountySlotStatus.Completed),
                BountyReputationService.GetRank(character, zoneSubAreaId)))
            {
                CheckAndRefreshZone(character, zoneSubAreaId);
                slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
            }

            var routeState = GetSelectedRouteState(character, zoneSubAreaId, boardMode);
            if (ShouldRefillCompletedSlotsAfterRouteChoice(
                routeState,
                slots.Count(s => s.Status == BountySlotStatus.Available),
                slots.Count(s => s.Status == BountySlotStatus.Active),
                slots.Count(s => s.Status == BountySlotStatus.Completed && !s.IsCycleMilestone)))
            {
                RefillCompletedNormalSlots(character, zoneSubAreaId, slots);
                slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
            }

            return slots;
        }

        private static bool HasPendingTreasureReward(IEnumerable<BountySlotRecord> slots)
        {
            return slots != null && slots.Any(slot => slot != null &&
                slot.Status == BountySlotStatus.Completed &&
                !slot.TreasureRewardGranted &&
                !IsWarBountyObjective(slot.ObjectiveTypeEnum));
        }

        private void RetryPendingTreasureRewards(Character character, IEnumerable<BountySlotRecord> slots)
        {
            if (character == null || slots == null)
                return;

            foreach (var contract in slots.Where(slot => slot != null).ToList())
            {
                if (contract.Status == BountySlotStatus.Completed &&
                    !contract.TreasureRewardGranted &&
                    !IsWarBountyObjective(contract.ObjectiveTypeEnum))
                    TryDeliverPendingTreasureReward(character, contract);
            }
        }

        private bool TryDeliverPendingTreasureReward(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null)
                return false;

            if (contract.Status != BountySlotStatus.Completed ||
                contract.TreasureRewardGranted ||
                IsWarBountyObjective(contract.ObjectiveTypeEnum))
                return true;

            bool delivered;
            try
            {
                delivered = BountyTreasureRewardService.TryGiveTreasure(character, contract);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountySlotManager] Treasure delivery threw for completed contract {0}", contract.Id);
                delivered = false;
            }

            if (!delivered)
            {
                Logger.Warn("[BountySlotManager] Treasure reward remains pending for completed contract {0}",
                    contract.Id);
                return false;
            }

            try
            {
                contract.TreasureRewardGranted = true;
                ExecuteDb(() =>
                {
                    using (var transaction = Database.GetTransaction())
                    {
                        // Persist the item before acknowledging the flag. Both
                        // operations must commit together or the next retry
                        // would either duplicate or lose the treasure.
                        character.Inventory.Save(Database, false);
                        Database.Update(contract);
                        transaction.Complete();
                    }
                });
                character.SaveLater();
                return true;
            }
            catch (Exception ex)
            {
                // Keep the durable flag pending if the acknowledgement could
                // not be saved; the next board access will retry the delivery.
                contract.TreasureRewardGranted = false;
                Logger.Error(ex, "[BountySlotManager] Could not acknowledge treasure reward for contract {0}",
                    contract.Id);
                return false;
            }
        }

        internal Dictionary<string, object> BuildHuntingSeriesOverlayPayload(Character character, int subAreaId)
        {
            var state = EnsureHuntingSeriesState(character, subAreaId);
            if (state?.IsComplete == true && !character.HasTitle(BountyCampaign.ScoutTitleId))
            {
                BountyCampaign.SendTitleOverlay(character.Client);
                character.AddTitle(BountyCampaign.ScoutTitleId);
                character.SaveLater();
            }
            var payload = BountyHuntingSeriesService.BuildOverlayEntry(
                state,
                GetHuntingSeriesFamilyName(state),
                GetSubAreaDisplayName(state?.SubAreaAId ?? 0),
                GetSubAreaDisplayName(state?.SubAreaBId ?? 0),
                GetHuntingSeriesFinalPreview(state));
            if (state?.IsComplete == true)
                payload["nextRegion"] = GetNextCampaignDestination(state, character);
            payload["titleOwned"] = character != null && character.HasTitle(BountyCampaign.ScoutTitleId);
            payload["region"] = BountyQuestBridge.ResolveLocalizedTargetName(World.Instance.GetArea(state?.AreaId ?? 0)?.Record?.NameId ?? 0) ?? "Expédition";
            return payload;
        }

        private string GetNextCampaignDestination(BountyHuntingSeriesState state, Character character)
        {
            var currentLevel = Math.Max(GetSubAreaLevel(state.SubAreaAId), GetSubAreaLevel(state.SubAreaBId));
            var destination = NpcManager.Instance.GetNpcSpawns()
                .Where(spawn => string.Equals(NpcProfileCache.Instance.Get(spawn.NpcId)?.Profile?.Kind,
                    "bounty_board", StringComparison.OrdinalIgnoreCase))
                .Select(spawn => World.Instance.GetMap(spawn.MapId))
                .Where(map => map?.SubArea?.Area != null && map.SubArea.Area.Id != state.AreaId &&
                    GetSubAreaLevel(map.SubArea.Id) > currentLevel && !IsWorldScopeZone(map.SubArea.Id))
                .OrderBy(map => GetSubAreaLevel(map.SubArea.Id)).ThenBy(map => map.Id)
                .FirstOrDefault(map => BuildHuntingSeriesCandidates(map.SubArea.Id, character).Count >= 2);
            if (destination == null)
                return "Retrouvez les autres milices pour découvrir leurs contrats, ou repartez en expédition ici.";
            return string.Format("Prochaine région : {0} · niveau {1}. Retrouvez le tableau en [{2}, {3}].",
                GetSubAreaDisplayName(destination.SubArea.Id), GetSubAreaLevel(destination.SubArea.Id),
                destination.Position.X, destination.Position.Y);
        }

        internal bool IsHuntingCampaignComplete(Character character, int subAreaId)
        {
            return character != null && BountyHuntingSeriesService.Get(character.Id,
                GetAreaIdFromSubArea(ResolveBoardZoneSubAreaId(subAreaId)))?.IsComplete == true;
        }

        internal bool ReplayHuntingCampaign(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return false;
            var zone = ResolveBoardZoneSubAreaId(subAreaId);
            lock (GetSlotLock(GetCacheKey(character.Id, zone, BountyBoardMode.Hunting)))
            {
                if (!IsHuntingCampaignComplete(character, zone))
                    return false;
                var completedSlots = LoadSlotsFromDb(character.Id, zone, BountyBoardMode.Hunting);
                RetryPendingTreasureRewards(character, completedSlots);
                if (completedSlots.Any(slot => slot.Status == BountySlotStatus.Completed && !slot.TreasureRewardGranted))
                    return false;
                if (!character.HasTitle(BountyCampaign.ScoutTitleId))
                {
                    BountyCampaign.SendTitleOverlay(character.Client);
                    character.AddTitle(BountyCampaign.ScoutTitleId);
                    character.SaveLater();
                }
                var next = DrawHuntingSeriesState(character, zone, GetAreaIdFromSubArea(zone));
                if (next == null)
                    return false;
                DeleteHuntingSeriesSlots(character, zone);
                BountyHuntingSeriesService.Save(next);
                InvalidateCache(character.Id, zone);
                Logger.Info("[BountyCampaign] Replay Character={0}, Area={1}", character.Id, next.AreaId);
                return true;
            }
        }

        private BountyHuntingSeriesState EnsureHuntingSeriesState(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return null;

            var zoneSubAreaId = ResolveBoardZoneSubAreaId(subAreaId);
            var areaId = GetAreaIdFromSubArea(zoneSubAreaId);
            if (areaId <= 0)
                return null;

            var state = BountyHuntingSeriesService.Ensure(character.Id, areaId,
                () => DrawHuntingSeriesState(character, zoneSubAreaId, areaId));
            if (state == null || state.IsComplete || HasUsableHuntingSeriesPools(state))
                return state;

            Logger.Warn(
                "[BountySlotManager] Hunting series has an empty monster pool Character={0}, Area={1}, SubAreaA={2}, SubAreaB={3}; redrawing",
                character.Id, areaId, state.SubAreaAId, state.SubAreaBId);

            // The series state and its cards are one persisted aggregate. Delete
            // the old cards as well, otherwise a three-card chapter-1 batch can
            // pass the count check after the state redraw and remain unplayable.
            DeleteHuntingSeriesSlots(character, zoneSubAreaId);
            BountyHuntingSeriesService.Delete(character.Id, areaId);
            return BountyHuntingSeriesService.Ensure(character.Id, areaId,
                () => DrawHuntingSeriesState(character, zoneSubAreaId, areaId));
        }

        private BountyHuntingSeriesState DrawHuntingSeriesState(Character character,
            int zoneSubAreaId, int areaId)
        {
            var candidates = BuildHuntingSeriesCandidates(zoneSubAreaId, character);
            if (!BountyHuntingSeriesService.TrySelectInitial(
                character.Id, areaId, candidates, Rng, out var selected))
                return null;

            var finalDungeon = SelectHuntingSeriesFinalDungeon(selected, character);
            if (finalDungeon == null)
            {
                Logger.Warn(
                    "[BountySlotManager] Could not select a final dungeon for new hunting series Character={0}, Area={1}",
                    character.Id, areaId);
                return null;
            }

            return selected.With(finalDungeonId: finalDungeon.Id);
        }

        private bool HasUsableHuntingSeriesPools(BountyHuntingSeriesState state)
        {
            if (state == null || _subAreaMonstersCache.Count == 0)
                return true;

            return HasUsableHuntingSeriesPools(
                GetMonstersInSubArea(state.SubAreaAId),
                GetMonstersInSubArea(state.SubAreaBId));
        }

        internal static bool HasUsableHuntingSeriesPools(IEnumerable<int> subAreaAPool,
            IEnumerable<int> subAreaBPool)
        {
            return (subAreaAPool ?? Enumerable.Empty<int>()).Any() &&
                (subAreaBPool ?? Enumerable.Empty<int>()).Any();
        }

        private List<BountyHuntingSeriesSubArea> BuildHuntingSeriesCandidates(
            int zoneSubAreaId, Character character)
        {
            var candidateIds = IsWorldScopeZone(zoneSubAreaId)
                ? BuildWorldScopeCandidateSubAreaIds(character)
                : GetEligibleMonsterSubAreasInZone(zoneSubAreaId, ResolveBountyPoolSubAreaId(zoneSubAreaId, character))
                    .Distinct()
                    .Where(id => id > 0 && HasOpenWorldSpawnableMap(id))
                    .ToList();

            var candidates = new List<BountyHuntingSeriesSubArea>();
            foreach (var candidateId in candidateIds)
            {
                var monsters = GetMonstersInSubArea(candidateId)
                    .Select(monsterId => new BountyHuntingSeriesMonster(
                        monsterId, ResolveMonsterFamilyId(monsterId)))
                    .Where(monster => monster.MonsterId > 0)
                    .ToList();
                if (monsters.Count == 0)
                    continue;

                candidates.Add(new BountyHuntingSeriesSubArea(
                    candidateId, GetSubAreaLevel(candidateId), monsters));
            }

            return candidates;
        }

        /// <summary>
        /// SOLOFUS: bounty boards standing in a configured world-scope sub-area
        /// (city boards like the Bonta/Brakmar militias, world_config.xml) dispatch
        /// destination contracts across the World of the Twelve instead of using
        /// the zone the player stands in. Wild boards keep zone behavior.
        /// </summary>
        public bool IsWorldScopeZone(int subAreaId)
        {
            if (subAreaId <= 0)
                return false;

            if (WorldScopeBoardSubAreas.Contains(subAreaId))
                return true;

            // Generation/repair paths may canonicalize the zone first; match either form.
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            return zoneSubAreaId != subAreaId && WorldScopeBoardSubAreas.Contains(zoneSubAreaId);
        }

        private static HashSet<int> m_worldScopeBoardSubAreas;

        private static HashSet<int> WorldScopeBoardSubAreas
        {
            get
            {
                if (m_worldScopeBoardSubAreas == null)
                {
                    m_worldScopeBoardSubAreas = new HashSet<int>(
                        (Settings.BountyWorldScopeBoardSubAreaIds ?? string.Empty)
                        .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(entry => int.TryParse(entry.Trim(), out var parsed) ? parsed : 0)
                        .Where(entry => entry > 0));
                }

                return m_worldScopeBoardSubAreas;
            }
        }

        /// <summary>
        /// SOLOFUS: world-scope boards keep slot storage on the board's own sub-area;
        /// only their generation pool is substituted with destination sub-areas.
        /// </summary>
        private int ResolveBoardZoneSubAreaId(int subAreaId)
        {
            return IsWorldScopeZone(subAreaId) ? subAreaId : ResolveBountyZoneSubAreaId(subAreaId);
        }

        private List<int> BuildWorldScopeCandidateSubAreaIds(Character character)
        {
            var characterLevel = Math.Max(1, (int)(character?.Level ?? 1));
            var eligibleLevel = ResolveEligibleBountyZoneLevel(characterLevel, 0);
            var candidates = _subAreaMonstersCache.Keys
                .Select(id => new BountySubAreaLevel(id, GetSubAreaLevel(id)));

            // The board's own city zone has no monster pool, so it never appears in
            // the cache keys and cannot be drawn as a destination.
            return FilterSubAreaIdsInWorldScopeBand(candidates, characterLevel, eligibleLevel)
                .Where(id => id > 0 &&
                             !_dungeonSubAreaIds.Contains(id) &&
                             GetAreaIdFromSubArea(id) != INCARNAM_AREA_ID &&
                             HasOpenWorldSpawnableMap(id))
                .ToList();
        }

        private DungeonRecord SelectHuntingSeriesFinalDungeon(BountyHuntingSeriesState state,
            Character character)
        {
            if (state == null || character == null)
                return null;

            var relatedDungeons = GetDungeonsAttachedToSubArea(state.SubAreaAId)
                .Concat(GetDungeonsAttachedToSubArea(state.SubAreaBId));
            var recruiterAreaDungeons = GetDungeonsInArea(state.AreaId);

            return BountyHuntingSeriesService.SelectFinalDungeon(
                character.Level,
                relatedDungeons,
                recruiterAreaDungeons,
                GetAllDungeons(),
                Rng);
        }

        private List<DungeonRecord> GetDungeonsInArea(int areaId)
        {
            if (areaId <= 0)
                return new List<DungeonRecord>();

            var area = World.Instance.GetArea(areaId);
            if (area == null || _subAreaToDungeons == null)
                return new List<DungeonRecord>();

            return area.SubAreas
                .SelectMany(subArea => _subAreaToDungeons.TryGetValue(subArea.Id, out var dungeons)
                    ? dungeons
                    : Enumerable.Empty<DungeonRecord>())
                .Where(dungeon => dungeon != null)
                .GroupBy(dungeon => dungeon.Id)
                .Select(group => group.First())
                .ToList();
        }

        private List<DungeonRecord> GetDungeonsAttachedToSubArea(int subAreaId)
        {
            if (subAreaId <= 0 || _subAreaToDungeons == null ||
                !_subAreaToDungeons.TryGetValue(subAreaId, out var dungeons) ||
                dungeons == null || dungeons.Count == 0)
                return new List<DungeonRecord>();

            return dungeons
                .Where(dungeon => dungeon != null)
                .GroupBy(dungeon => dungeon.Id)
                .Select(group => group.First())
                .ToList();
        }

        private List<BountySlotRecord> GetHuntingSeriesSlotsForZone(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return new List<BountySlotRecord>();

            var zoneSubAreaId = ResolveBoardZoneSubAreaId(subAreaId);
            var state = EnsureHuntingSeriesState(character, zoneSubAreaId);
            if (state == null)
                return new List<BountySlotRecord>();
            if (state.IsComplete)
                return LoadSlotsFromDb(character.Id, zoneSubAreaId, BountyBoardMode.Hunting);

            var cacheKey = GetCacheKey(character.Id, zoneSubAreaId, BountyBoardMode.Hunting);
            if (_characterSlots.TryGetValue(cacheKey, out var cached) &&
                HasCurrentHuntingSeriesBatch(cached, state))
                return cached;

            lock (GetSlotLock(cacheKey))
            {
                if (_characterSlots.TryGetValue(cacheKey, out cached) &&
                    HasCurrentHuntingSeriesBatch(cached, state))
                    return cached;

                RemoveLegacyHuntingSlots(character, zoneSubAreaId);
                var records = LoadSlotsFromDb(character.Id, zoneSubAreaId, BountyBoardMode.Hunting);
                if (!HasCurrentHuntingSeriesBatch(records, state))
                    records = MaterializeHuntingSeriesBatch(character, zoneSubAreaId, state);

                if (records.Count > 0)
                    _characterSlots[cacheKey] = records;
                return records;
            }
        }

        private bool HasCurrentHuntingSeriesBatch(IEnumerable<BountySlotRecord> records,
            BountyHuntingSeriesState state)
        {
            if (records == null || state == null)
                return false;

            var expectedCount = state.IsFinale ? 1 : 3;
            var expectedBatch = state.CurrentChapter;
            var current = records.Where(slot => slot != null &&
                slot.SeriesBatch == expectedBatch &&
                (state.IsFinale
                    ? BountyHuntingSeriesService.IsFinalSlot(slot)
                    : BountyHuntingSeriesService.IsSeriesSlot(slot)))
                .ToList();
            var expectedScopeSubAreaId = state.IsFinale || expectedBatch >= 2
                ? state.SubAreaBId
                : state.SubAreaAId;
            return current.Count == expectedCount && records.Count() == expectedCount &&
                current.All(slot => slot.ScopeSubAreaId == expectedScopeSubAreaId);
        }

        private List<BountySlotRecord> MaterializeHuntingSeriesBatch(
            Character character, int zoneSubAreaId, BountyHuntingSeriesState state)
        {
            DeleteHuntingSeriesSlots(character, zoneSubAreaId);

            var slots = new List<BountySlotRecord>();
            var excludedMonsterIds = new HashSet<int>();
            var count = state.IsFinale ? 1 : 3;
            for (var slotIndex = 0; slotIndex < count; slotIndex++)
            {
                var slot = GenerateHuntingSeriesSlot(character, zoneSubAreaId, state,
                    slotIndex, excludedMonsterIds);
                if (slot == null || slot.Targets == null || slot.Targets.Count == 0)
                {
                    DeleteHuntingSeriesSlots(character, zoneSubAreaId);
                    return new List<BountySlotRecord>();
                }

                if (!TryInsertSlot(slot, slots))
                {
                    DeleteHuntingSeriesSlots(character, zoneSubAreaId);
                    return new List<BountySlotRecord>();
                }
            }

            Logger.Info(
                "[BountySlotManager] Materialized hunting series Character={0}, Area={1}, Chapter={2}, Step={3}, Contracts={4}",
                character.Id, state.AreaId, state.CurrentChapter, state.Step, slots.Count);
            return slots;
        }

        private BountySlotRecord GenerateHuntingSeriesSlot(Character character, int zoneSubAreaId,
            BountyHuntingSeriesState state, int slotIndex, HashSet<int> excludedMonsterIds)
        {
            var chapter = state.CurrentChapter;
            var zoneLevel = Math.Max(GetSubAreaLevel(state.SubAreaAId), GetSubAreaLevel(state.SubAreaBId));
            var rarity = GetHuntingSeriesRarity(chapter);
            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);

            if (state.IsFinale)
            {
                if (state.FinalDungeonId > 0)
                {
                    var dungeon = GetAllDungeons().FirstOrDefault(entry => entry.Id == state.FinalDungeonId);
                    if (dungeon != null)
                    {
                        var dungeonSlot = new BountySlotRecord
                        {
                            CharacterId = character.Id,
                            SubAreaId = zoneSubAreaId,
                            Slot = 0,
                            ObjectiveType = (int)BountyObjectiveType.DefeatDungeon,
                            Rarity = BountyRarity.Epic,
                            Status = BountySlotStatus.Available,
                            ExpiresAt = expiresAt,
                            TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Epic),
                            DisplayName = "Finale — Assaut du donjon",
                            BoardMode = BountyBoardMode.Hunting,
                            CycleRoute = BountyHuntingSeriesService.FinalSlotMarker,
                            SeriesBatch = 4,
                            ScopeSubAreaId = state.SubAreaBId,
                            EffectiveZoneLevel = zoneLevel,
                            Targets = new List<BountyTarget> { new BountyTarget(dungeon.Id, 1) }
                        };
                        ApplyRewardScope(dungeonSlot, state.SubAreaBId);
                        dungeonSlot.EffectiveZoneLevel = Math.Max(1,
                            Math.Min(200, dungeon.OptimalPlayerLevel));
                        return dungeonSlot;
                    }
                }

                // Keep the old finale only for series rows created before
                // final dungeons became mandatory. New series are rejected
                // during creation if no dungeon can be selected.
                var finalPool = GetHuntingSeriesMonsterPool(state, includeBothSubAreas: true);
                var finalTargetCount = Math.Min(4, finalPool.Count);
                if (finalTargetCount <= 0)
                    return null;

                // The finale gets a zone-relative kill budget instead of a
                // fixed absolute count. Distribute that budget across the
                // selected targets and keep family diversity when the zone
                // provides it.
                var finalBudget = BountyHuntingSeriesService.GetFinalKillBudget(zoneLevel);
                var finalMinimum = Math.Max(
                    BountyHuntingSeriesService.GetMinimumKillCount(zoneLevel, 3) + 2,
                    (int)Math.Ceiling(finalBudget / (double)finalTargetCount));
                var finalMaximum = Math.Max(
                    BountyHuntingSeriesService.GetMaximumKillCount(zoneLevel, 3) + 5,
                    finalMinimum + 3);
                var finalTargets = SelectFinalHuntingMonsterIds(finalPool, finalTargetCount)
                    .Select(monsterId => new BountyTarget(monsterId,
                        Rng.Next(finalMinimum, finalMaximum + 1)))
                    .ToList();
                var finalSlot = new BountySlotRecord
                {
                    CharacterId = character.Id,
                    SubAreaId = zoneSubAreaId,
                    Slot = 0,
                    ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                    Rarity = BountyRarity.Epic,
                    Status = BountySlotStatus.Available,
                    ExpiresAt = expiresAt,
                    TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Epic),
                    DisplayName = "Finale — Chasse massive",
                    BoardMode = BountyBoardMode.Hunting,
                    CycleRoute = BountyHuntingSeriesService.FinalSlotMarker,
                    SeriesBatch = 4,
                    ScopeSubAreaId = state.SubAreaBId,
                    EffectiveZoneLevel = zoneLevel,
                    Targets = finalTargets
                };
                ApplyRewardScope(finalSlot, state.SubAreaBId);
                return finalSlot;
            }

            var pool = GetHuntingSeriesMonsterPool(state, chapter == 3);
            var primaryPool = pool.Where(monsterId => ResolveMonsterFamilyId(monsterId) == state.MainFamilyId)
                .ToList();
            var targetPool = chapter < 3 && primaryPool.Count > 0 ? primaryPool : pool;
            var targetCount = Math.Min(BountyCampaign.GetTargetCount(chapter, slotIndex), targetPool.Count);
            if (targetCount <= 0)
                return null;

            var available = targetPool.Where(monsterId => !excludedMonsterIds.Contains(monsterId)).ToList();
            if (available.Count < targetCount)
                available = targetPool;

            var selectedIds = new List<int>();
            if (slotIndex == 2)
            {
                // A few of the strongest naturally present monsters, without custom stats.
                selectedIds.Add(targetPool.OrderByDescending(id =>
                    MonsterManager.Instance.GetTemplate(id)?.Grades?.Select(grade => (int)grade.Level).DefaultIfEmpty(1).Max() ?? 1)
                    .ThenBy(id => id).First());
            }
            else if (chapter == 3 && targetCount >= 2)
            {
                // Every contract in chapter 3 must visibly bridge the two
                // drawn sub-areas, rather than merely drawing from their
                // union by chance.
                AddRandomHuntingTarget(selectedIds, available,
                    GetMonstersInSubArea(state.SubAreaAId));
                AddRandomHuntingTarget(selectedIds, available,
                    GetMonstersInSubArea(state.SubAreaBId));

                var secondary = available.FirstOrDefault(monsterId =>
                    !selectedIds.Contains(monsterId) &&
                    ResolveMonsterFamilyId(monsterId) != state.MainFamilyId);
                if (secondary > 0 && selectedIds.Count < targetCount)
                    selectedIds.Add(secondary);
            }
            selectedIds.AddRange(available
                .Where(monsterId => !selectedIds.Contains(monsterId))
                .OrderBy(_ => Rng.Next())
                .Take(Math.Max(0, targetCount - selectedIds.Count)));
            if (selectedIds.Count == 0)
                return null;

            var budget = BountyCampaign.GetKillBudget(zoneLevel, chapter, slotIndex);
            var targets = selectedIds.Select((monsterId, index) => new BountyTarget(monsterId,
                budget / selectedIds.Count + (index < budget % selectedIds.Count ? 1 : 0))).ToList();
            foreach (var monsterId in selectedIds)
                excludedMonsterIds.Add(monsterId);

            var subAreasLabel = chapter == 1
                ? GetContractScopeLabel(new[] { state.SubAreaAId })
                : chapter == 2
                    ? GetContractScopeLabel(new[] { state.SubAreaBId })
                    : GetContractScopeLabel(new[] { state.SubAreaAId, state.SubAreaBId });
            var slotRecord = new BountySlotRecord
            {
                CharacterId = character.Id,
                SubAreaId = zoneSubAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = BountyCampaign.GetMissionName(slotIndex) + " — " + subAreasLabel,
                BoardMode = BountyBoardMode.Hunting,
                CycleRoute = BountyHuntingSeriesService.SlotMarker,
                SeriesBatch = chapter,
                ScopeSubAreaId = chapter == 1 ? state.SubAreaAId : state.SubAreaBId,
                EffectiveZoneLevel = zoneLevel,
                Targets = targets
            };
            ApplyRewardScope(slotRecord, slotRecord.ScopeSubAreaId);
            return slotRecord;
        }

        private List<int> GetHuntingSeriesMonsterPool(BountyHuntingSeriesState state,
            bool includeBothSubAreas)
        {
            var ids = includeBothSubAreas
                ? new[] { state.SubAreaAId, state.SubAreaBId }
                : state.CurrentChapter == 2
                    ? new[] { state.SubAreaBId }
                    : new[] { state.SubAreaAId };
            return ids.SelectMany(GetMonstersInSubArea).Distinct().ToList();
        }

        private void AddRandomHuntingTarget(List<int> selectedIds,
            IEnumerable<int> availableIds, IEnumerable<int> sourceIds)
        {
            if (selectedIds == null || availableIds == null || sourceIds == null)
                return;

            var candidate = availableIds
                .Intersect(sourceIds)
                .Where(monsterId => !selectedIds.Contains(monsterId))
                .OrderBy(_ => Rng.Next())
                .FirstOrDefault();
            if (candidate > 0)
                selectedIds.Add(candidate);
        }

        private List<int> SelectFinalHuntingMonsterIds(IEnumerable<int> monsterIds, int targetCount)
        {
            var pool = (monsterIds ?? Enumerable.Empty<int>())
                .Where(monsterId => monsterId > 0)
                .Distinct()
                .ToList();
            var desiredCount = Math.Min(Math.Max(0, targetCount), pool.Count);
            if (desiredCount == 0)
                return new List<int>();

            var selected = new List<int>();
            var familyGroups = pool
                .Select(monsterId => new { MonsterId = monsterId, FamilyId = ResolveMonsterFamilyId(monsterId) })
                .Where(entry => entry.FamilyId > 0)
                .GroupBy(entry => entry.FamilyId)
                .OrderBy(_ => Rng.Next())
                .ToList();

            foreach (var family in familyGroups.Take(desiredCount))
                selected.Add(family.OrderBy(_ => Rng.Next()).First().MonsterId);

            if (selected.Count < desiredCount)
            {
                selected.AddRange(pool
                    .Where(monsterId => !selected.Contains(monsterId))
                    .OrderBy(_ => Rng.Next())
                    .Take(desiredCount - selected.Count));
            }

            return selected;
        }

        private static BountyRarity GetHuntingSeriesRarity(int chapter)
        {
            return chapter >= 4 ? BountyRarity.Epic
                : chapter >= 3 ? BountyRarity.Rare : BountyRarity.Common;
        }

        private void RemoveLegacyHuntingSlots(Character character, int zoneSubAreaId)
        {
            var allSlots = ExecuteDb(() => Database.Query<BountySlotRecord>(
                "SELECT * FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1",
                character.Id, zoneSubAreaId).ToList());
            var legacy = allSlots.Where(slot => !slot.IsHuntingSeries &&
                (!slot.BoardMode.HasValue || slot.BoardMode == BountyBoardMode.Hunting) &&
                (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters ||
                 slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon))
                .ToList();
            if (legacy.Count == 0)
                return;

            foreach (var slot in legacy.Where(slot => slot.Status == BountySlotStatus.Active))
                BountyQuestBridge.ReleaseSessionIds(character.Client, slot);

            var ids = string.Join(",", legacy.Select(slot => slot.Id).Where(id => id > 0));
            if (!string.IsNullOrWhiteSpace(ids))
                ExecuteDb(() => Database.Execute(
                    "DELETE FROM bounty_slots WHERE CharacterId = @0 AND Id IN (" + ids + ")",
                    character.Id));
            InvalidateCache(character.Id, zoneSubAreaId);
            Logger.Info("[BountySlotManager] Migrated {0} legacy hunting slot(s) for Character={1}, SubArea={2}",
                legacy.Count, character.Id, zoneSubAreaId);
        }

        private void DeleteHuntingSeriesSlots(Character character, int zoneSubAreaId)
        {
            var slots = ExecuteDb(() => Database.Query<BountySlotRecord>(
                "SELECT * FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND CycleRoute IN ('HUNTING_SERIES','HUNTING_SERIES_FINAL')",
                character.Id, zoneSubAreaId).ToList());
            foreach (var slot in slots.Where(slot => slot.Status == BountySlotStatus.Active))
                BountyQuestBridge.ReleaseSessionIds(character.Client, slot);

            ExecuteDb(() => Database.Execute(
                "DELETE FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND CycleRoute IN ('HUNTING_SERIES','HUNTING_SERIES_FINAL')",
                character.Id, zoneSubAreaId));
            InvalidateCache(character.Id, zoneSubAreaId);
        }

        private bool AdvanceHuntingSeriesAfterCompletion(Character character,
            BountySlotRecord completedContract)
        {
            if (character == null || completedContract == null)
                return false;

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(completedContract.SubAreaId);
            var areaId = GetAreaIdFromSubArea(zoneSubAreaId);
            if (areaId <= 0)
                return false;

            var state = BountyHuntingSeriesService.Get(character.Id, areaId) ??
                        EnsureHuntingSeriesState(character, zoneSubAreaId);
            if (state == null)
                return false;

            if (!BountyCampaign.CanComplete(state, completedContract))
                return false;

            if (state.IsFinale)
            {
                BountyHuntingSeriesService.Save(state.With(step: 10, completedInChapter: 0));
                InvalidateCache(character.Id, zoneSubAreaId);
                BountyCampaign.SendTitleOverlay(character.Client);
                if (!character.HasTitle(BountyCampaign.ScoutTitleId))
                    character.AddTitle(BountyCampaign.ScoutTitleId);
                character.SendServerMessage("Campagne accomplie ! Votre titre de la milice est disponible dans Titres et ornements.");
                character.SaveLater();
                Logger.Info("[BountyCampaign] Completed Character={0}, Area={1}, Dungeon={2}",
                    character.Id, areaId, state.FinalDungeonId);
                return true;
            }

            var nextState = BountyHuntingSeriesService.AdvanceNormal(state);
            BountyHuntingSeriesService.Save(nextState);
            InvalidateCache(character.Id, zoneSubAreaId);

            if (nextState.ChapterJustCompleted)
            {
                var nextSlots = GetHuntingSeriesSlotsForZone(character, zoneSubAreaId);
                Logger.Info(
                    "[BountySlotManager] Hunting series chapter advanced for Character={0}, Area={1}, Step={2}, Chapter={3}, Contracts={4}",
                    character.Id, areaId, nextState.Step, nextState.CurrentChapter, nextSlots.Count);
            }

            return true;
        }

        private bool ResetHuntingSeries(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return false;

            var zoneSubAreaId = ResolveBoardZoneSubAreaId(subAreaId);
            var areaId = GetAreaIdFromSubArea(zoneSubAreaId);
            var existingSlots = LoadSlotsFromDb(character.Id, zoneSubAreaId, BountyBoardMode.Hunting);
            var hadSeries = existingSlots.Any(slot => slot.IsHuntingSeries);

            DeleteHuntingSeriesSlots(character, zoneSubAreaId);
            if (areaId > 0)
                BountyHuntingSeriesService.Delete(character.Id, areaId);

            var nextDraw = areaId > 0
                ? EnsureHuntingSeriesState(character, zoneSubAreaId)
                : null;
            var nextSlots = nextDraw == null
                ? new List<BountySlotRecord>()
                : GetHuntingSeriesSlotsForZone(character, zoneSubAreaId);

            Logger.Info(
                "[BountySlotManager] Hunting series abandoned for Character={0}, Area={1}; reset={2}, contracts={3}",
                character.Id, areaId, hadSeries || nextDraw != null, nextSlots.Count);
            BountyReputationService.SendCurrentZoneUiOverlay(character);
            return hadSeries || nextDraw != null;
        }

        private bool ReplaceHuntingSeriesContract(Character character, BountySlotRecord slot)
        {
            if (character == null || slot == null || slot.IsHuntingSeriesFinal)
                return false;

            var zoneSubAreaId = ResolveBoardZoneSubAreaId(slot.SubAreaId);
            var areaId = GetAreaIdFromSubArea(zoneSubAreaId);
            if (areaId <= 0)
                return false;

            var state = BountyHuntingSeriesService.Get(character.Id, areaId);
            if (!BountyHuntingSeriesService.CanReplaceNormalContract(state, slot.SeriesBatch))
                return false;

            var currentBatch = LoadSlotsFromDb(character.Id, zoneSubAreaId, BountyBoardMode.Hunting)
                .Where(candidate => candidate != null && candidate.IsHuntingSeries)
                .ToList();
            if (!HasCurrentHuntingSeriesBatch(currentBatch, state))
                return false;

            var currentSlot = currentBatch.FirstOrDefault(candidate => candidate.Id == slot.Id);
            if (currentSlot == null || (currentSlot.Status != BountySlotStatus.Active &&
                currentSlot.Status != BountySlotStatus.Available))
                return false;

            var excludedMonsterIds = new HashSet<int>(currentBatch
                .Where(candidate => candidate.Id != slot.Id)
                .SelectMany(candidate => candidate.Targets ?? new List<BountyTarget>())
                .Select(target => target.MonsterId)
                .Where(monsterId => monsterId > 0));
            var replacement = GenerateHuntingSeriesSlot(character, zoneSubAreaId, state,
                currentSlot.Slot, excludedMonsterIds);
            if (replacement == null || replacement.Targets == null || replacement.Targets.Count == 0)
                return false;

            BountyQuestBridge.ReleaseSessionIds(character.Client, slot);
            ApplySlotData(slot, replacement);
            ExecuteDb(() => Database.Update(slot));
            InvalidateCache(character.Id, zoneSubAreaId);

            Logger.Info(
                "[BountySlotManager] Hunting-series card abandoned for Character={0}, Area={1}, Slot={2}, Chapter={3}; progress kept at Step={4}, CompletedInChapter={5}",
                character.Id, areaId, slot.Id, state.CurrentChapter, state.Step, state.CompletedInChapter);
            BountyReputationService.SendCurrentZoneUiOverlay(character);
            return true;
        }

        private string GetHuntingSeriesFamilyName(BountyHuntingSeriesState state)
        {
            if (state == null)
                return string.Empty;

            var template = MonsterManager.Instance.GetTemplate(state.MainMonsterId);
            return BountyQuestBridge.ResolveLocalizedTargetName(template?.Race?.NameId ?? template?.NameId ?? 0) ?? "Faune locale";
        }

        private string GetSubAreaDisplayName(int subAreaId)
        {
            return subAreaId > 0
                ? BountyQuestBridge.ResolveLocalizedTargetName(World.Instance.GetSubArea(subAreaId)?.Record?.NameId ?? 0) ?? "Zone de chasse"
                : string.Empty;
        }

        private string GetHuntingSeriesFinalPreview(BountyHuntingSeriesState state)
        {
            if (state == null)
                return string.Empty;
            if (state.FinalDungeonId <= 0)
                return "Chasse finale massive — plusieurs familles";

            var dungeon = GetAllDungeons().FirstOrDefault(entry => entry.Id == state.FinalDungeonId);
            if (dungeon == null)
                return "Assaut du donjon";
            return dungeon.NameId > 0
                ? BountyQuestBridge.ResolveLocalizedTargetName(dungeon.NameId) ?? "Assaut du donjon"
                : "Assaut du donjon";
        }

        private static BountyCycleState GetSelectedRouteState(Character character, int subAreaId,
            BountyBoardMode? boardMode)
        {
            if (character == null || !boardMode.HasValue || boardMode == BountyBoardMode.Mixed)
                return null;

            BountyCycleCategory category;
            switch (boardMode.Value)
            {
                case BountyBoardMode.Gathering:
                    category = BountyCycleCategory.Gathering;
                    break;
                case BountyBoardMode.Crafting:
                    category = BountyCycleCategory.Crafting;
                    break;
                case BountyBoardMode.PvP:
                    category = BountyCycleCategory.War;
                    break;
                default:
                    category = BountyCycleCategory.Hunting;
                    break;
            }

            var areaId = BountyReputationService.ResolveAreaId(subAreaId);
            return BountyCycleService.GetStates(character.Id, areaId)
                .FirstOrDefault(state => state.Category == category);
        }

        internal static bool ShouldRefillCompletedSlotsAfterRouteChoice(BountyCycleState state,
            int availableCount, int activeCount, int completedCount)
        {
            return state != null && state.Route.HasValue &&
                   state.PendingCheckpoint == BountyCycleCheckpoint.None &&
                   availableCount == 0 && activeCount > 0 && completedCount > 0;
        }

        private void RefillCompletedNormalSlots(Character character, int subAreaId,
            IEnumerable<BountySlotRecord> slots)
        {
            var completedSlots = slots
                .Where(slot => slot.Status == BountySlotStatus.Completed && !slot.IsCycleMilestone)
                .ToList();
            if (completedSlots.Count == 0)
                return;

            var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
            var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            foreach (var slot in completedSlots)
                RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);

            InvalidateCache(character.Id, subAreaId);
            Logger.Info("[BountySlotManager] Refilled {0} completed slots after route choice for Character {1} in SubArea {2}",
                completedSlots.Count, character.Id, subAreaId);
        }

        private static bool HasVisibleBoard(IEnumerable<BountySlotRecord> slots)
        {
            return slots != null && slots.Any(slot =>
                slot.Status == BountySlotStatus.Available ||
                slot.Status == BountySlotStatus.Active);
        }

        /// <summary>
        /// Read current persisted slots without generating, repairing, or refreshing them.
        /// Used by passive UI overlays during map load to avoid blocking the Area loop.
        /// </summary>
        public List<BountySlotRecord> GetPersistedSlotsForZone(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return new List<BountySlotRecord>();

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var areaId = GetAreaIdFromSubArea(zoneSubAreaId);
            var reputation = BountyReputationService.GetProgress(character.Id, areaId);
            var targetSlotCount = BountyReputationService.GetBoardSlotCount(reputation.Rank);

            return NormalizeSlots(LoadSlotsFromDb(character.Id, zoneSubAreaId, null))
                .Where(record => record.Slot < targetSlotCount)
                .ToList();
        }

        /// <summary>
        /// Force refresh all bounty slots for a character in a zone.
        /// Deletes persisted slots, invalidates cache, then regenerates a fresh set.
        /// </summary>
        public List<BountySlotRecord> ForceRefreshZone(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return new List<BountySlotRecord>();

            var characterId = character.Id;
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var zoneSubAreaIds = GetBountyZoneSubAreaIds(subAreaId);

            foreach (var id in zoneSubAreaIds)
            {
                ExecuteDb(() => Database.Execute(
                    "DELETE FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND (CycleRoute IS NULL OR CycleRoute NOT IN ('HUNTING_SERIES', 'HUNTING_SERIES_FINAL'))",
                    characterId,
                    id));
                InvalidateCache(characterId, id);
            }

            InvalidateCache(characterId, zoneSubAreaId);

            return LoadOrCreateSlots(character, zoneSubAreaId);
        }

        /// <summary>
        /// Regenerate all bounty slots for a character across every sub-area where they have contracts.
        /// Called automatically on level-up so newly accessible monster zones appear in their contracts.
        /// Preserves Active contracts, only refreshes Available/Expired slots.
        /// </summary>
        public void RegenerateOnLevelUp(Character character)
        {
            if (character == null)
                return;

            var characterId = character.Id;
            var subAreaIds = ExecuteDb(() => Database.Query<int>(
                "SELECT DISTINCT SubAreaId FROM bounty_slots WHERE CharacterId = @0",
                characterId).ToList());

            var refreshedCount = 0;
            foreach (var subAreaId in subAreaIds)
            {
                refreshedCount += RegenerateZoneAvailableSlots(character, subAreaId);
            }

            if (refreshedCount > 0)
                Logger.Info($"[BountySlotManager] Level-up regenerated {refreshedCount} contracts for {character.Name} (level {character.Level})");
            else
                Logger.Debug($"[BountySlotManager] Level-up for {character.Name} (level {character.Level}): no refreshable contracts");
        }

        /// <summary>
        /// Regenerate only Available/Expired slots in a single zone, preserving Active contracts.
        /// Returns the count of refreshed slots.
        /// </summary>
        internal int RegenerateZoneAvailableSlots(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return 0;

            var characterId = character.Id;
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(zoneSubAreaId, character);
            var cacheKey = GetCacheKey(characterId, zoneSubAreaId, null);

            lock (GetSlotLock(cacheKey))
            {
                var slots = LoadOrCreateSlots(character, zoneSubAreaId);
                var refreshableSlots = slots
                    .Where(IsManualRefreshCandidate)
                    .OrderBy(slot => slot.Slot)
                    .ToList();

                if (refreshableSlots.Count == 0)
                    return 0;

                var monsters = GetMonstersInZone(zoneSubAreaId, scopeSubAreaId);
                var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
                var reputation = BountyReputationService.GetProgress(character, zoneSubAreaId);
                var reputationRank = reputation.Rank;
                var refreshableSlotIds = new HashSet<int>(refreshableSlots.Select(slot => slot.Id));
                var excludedMonsterIds = new HashSet<int>();
                var excludedResourceIds = new HashSet<int>();
                var excludedResourceJobIds = new HashSet<int>();
                var excludedCraftIds = new HashSet<int>();
                var excludedCraftJobIds = new HashSet<int>();
                var excludedDungeonId = 0;
                var actualTypeCounts = new Dictionary<BountyObjectiveType, int>();

                // SOLOFUS: world-scope boards regenerate against destination pools.
                var isWorldScope = IsWorldScopeZone(zoneSubAreaId);
                var worldDestinations = isWorldScope
                    ? ResolveWorldScopeDestinationSubAreaIds(character, zoneSubAreaId, refreshableSlots.Count)
                    : new List<int>();

                // Preserve target tracking of non-refreshable (Active) slots
                foreach (var preservedSlot in slots.Where(slot => !refreshableSlotIds.Contains(slot.Id)))
                {
                    TrackSlotTargets(preservedSlot, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                    RegisterActualType(actualTypeCounts, preservedSlot.ObjectiveTypeEnum);
                }

                var refreshedCount = 0;
                foreach (var slot in refreshableSlots)
                {
                    var minimumRarity = BountyReputationService.GetMinimumRarityForSlot(reputation, slot.Slot);
                    var forcedObjectiveType = GetFillObjectiveTypeForBoardMode(slot.BoardMode);
                    var slotPoolSubAreaId = zoneSubAreaId;
                    var slotScopeSubAreaId = scopeSubAreaId;
                    var slotMonsters = monsters;
                    var destinationSubAreaId = 0;
                    if (isWorldScope)
                    {
                        var destination = worldDestinations.Count > 0
                            ? worldDestinations[refreshedCount % worldDestinations.Count]
                            : slot.EffectiveSubAreaId;
                        if (destination > 0 && destination != zoneSubAreaId)
                        {
                            destinationSubAreaId = destination;
                            slotPoolSubAreaId = destination;
                            slotScopeSubAreaId = destination;
                            slotMonsters = GetMonstersInZone(destination);
                        }
                    }

                    var regenerated = GenerateSingleSlot(slot.CharacterId, slot.SubAreaId, slot.Slot, slotMonsters, expiresAt,
                        forcedRarity: minimumRarity > BountyRarity.Common ? minimumRarity : (BountyRarity?)null,
                        forcedObjectiveType: forcedObjectiveType,
                        reputationRank: reputationRank,
                        excludedMonsterIds: excludedMonsterIds,
                        excludedResourceIds: excludedResourceIds,
                        excludedResourceJobIds: excludedResourceJobIds,
                        excludedCraftIds: excludedCraftIds,
                        excludedCraftJobIds: excludedCraftJobIds,
                        excludedDungeonId: excludedDungeonId,
                        scopeSubAreaId: slotScopeSubAreaId,
                        boardMode: slot.BoardMode,
                        allowFallbackObjectiveTypes: !forcedObjectiveType.HasValue,
                        destinationSubAreaId: destinationSubAreaId);
                    if (regenerated == null)
                        continue;

                    ApplyContractKind(regenerated, reputation, slot.Slot);

                    var boardModeForLimit = slot.BoardMode ?? BountyBoardMode.Mixed;
                    if (GetTypeCount(actualTypeCounts, regenerated.ObjectiveTypeEnum) >= GetMaxContractsPerBoard(regenerated.ObjectiveTypeEnum, boardModeForLimit))
                    {
                        var replacement = GenerateUnderrepresentedSlot(slot.CharacterId, slot.SubAreaId, slot.Slot,
                            monsters, expiresAt, regenerated.Rarity, actualTypeCounts, excludedMonsterIds,
                            excludedResourceIds, excludedCraftIds, excludedCraftJobIds, excludedDungeonId,
                            excludedResourceJobIds,
                            scopeSubAreaId);
                        if (replacement != null)
                        {
                            regenerated = replacement;
                            regenerated.BoardMode = slot.BoardMode;
                            ApplyContractKind(regenerated, reputation, slot.Slot);
                        }
                    }

                    ApplySlotData(slot, regenerated);
                    ExecuteDb(() => Database.Update(slot));
                    TrackSlotTargets(slot, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                    RegisterActualType(actualTypeCounts, slot.ObjectiveTypeEnum);
                    refreshedCount++;
                }

                return refreshedCount;
            }
        }

        public BountyRefreshOfferPreview GetRefreshOfferPreview(Character character, int subAreaId,
            BountyBoardMode? boardMode = null)
        {
            if (character == null || subAreaId <= 0)
                return BountyRefreshOfferPreview.Unavailable;

            if (boardMode == BountyBoardMode.Hunting)
                return BountyRefreshOfferPreview.Unavailable;

            if (boardMode == BountyBoardMode.PvP && !CanAccessWarBounties(character))
                return BountyRefreshOfferPreview.Unavailable;

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var state = LoadRefreshState(character.Id, zoneSubAreaId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(zoneSubAreaId, character);
            var zoneLevel = ResolveBountyZoneLevel(zoneSubAreaId, scopeSubAreaId);
            var rawCost = CalculateManualRefreshCost(zoneLevel, state.RefreshCountSinceReset);
            var reputation = BountyReputationService.GetProgress(character, zoneSubAreaId);
            var cost = rawCost > 0 && reputation.FreeRefreshCredits > 0 ? 0 : rawCost;
            var slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
            var refreshableOffers = slots.Count(IsManualRefreshCandidate);

            return new BountyRefreshOfferPreview(cost, zoneLevel, state.RefreshCountSinceReset,
                refreshableOffers, reputation.FreeRefreshCredits);
        }

        public bool TryRefreshAvailableOffers(Character character, int subAreaId, out BountyRefreshResult result,
            BountyBoardMode? boardMode = null)
        {
            result = BountyRefreshResult.Failed("Personnage ou zone invalide.");
            if (character == null || subAreaId <= 0)
                return false;

            if (boardMode == BountyBoardMode.Hunting)
            {
                result = BountyRefreshResult.Failed(
                    "La série de Chasse suit une progression fixe. Abandonnez la série pour obtenir un nouveau tirage.");
                return false;
            }

            if (boardMode == BountyBoardMode.PvP && !CanAccessWarBounties(character))
            {
                result = BountyRefreshResult.Failed("Les Primes de guerre sont accessibles à partir du niveau 20, hors Incarnam.");
                return false;
            }

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(zoneSubAreaId, character);
            var cacheKey = GetCacheKey(character.Id, zoneSubAreaId, boardMode);

            lock (GetSlotLock(cacheKey))
            {
                var slots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
                var refreshableSlots = slots
                    .Where(IsManualRefreshCandidate)
                    .OrderBy(slot => slot.Slot)
                    .ToList();

                if (refreshableSlots.Count == 0)
                {
                    result = BountyRefreshResult.Failed("Aucune offre disponible a rafraichir.");
                    return false;
                }

                var state = LoadRefreshState(character.Id, zoneSubAreaId);
                var zoneLevel = ResolveBountyZoneLevel(zoneSubAreaId, scopeSubAreaId);
                var rawCost = CalculateManualRefreshCost(zoneLevel, state.RefreshCountSinceReset);
                var reputation = BountyReputationService.GetProgress(character, zoneSubAreaId);
                var cost = rawCost > 0 && reputation.FreeRefreshCredits > 0 ? 0 : rawCost;

                if (cost > 0 && character.Inventory.Kamas < cost)
                {
                    result = BountyRefreshResult.Failed(
                        string.Format("Il vous faut {0} kamas pour rafraichir ces contrats.", FormatKamas(cost)),
                        cost,
                        zoneLevel,
                        refreshableSlots.Count);
                    return false;
                }

                var monsters = GetMonstersInZone(zoneSubAreaId, scopeSubAreaId);
                var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
                var reputationRank = reputation.Rank;
                var refreshableSlotIds = new HashSet<int>(refreshableSlots.Select(slot => slot.Id));
                var excludedMonsterIds = new HashSet<int>();
                var excludedResourceIds = new HashSet<int>();
                var excludedResourceJobIds = new HashSet<int>();
                var excludedCraftIds = new HashSet<int>();
                var excludedCraftJobIds = new HashSet<int>();
                var excludedDungeonId = 0;
                var actualTypeCounts = new Dictionary<BountyObjectiveType, int>();

                // SOLOFUS: world-scope boards regenerate against destination pools.
                var isWorldScope = IsWorldScopeZone(zoneSubAreaId);
                var worldDestinations = isWorldScope
                    ? ResolveWorldScopeDestinationSubAreaIds(character, zoneSubAreaId, refreshableSlots.Count)
                    : new List<int>();

                foreach (var preservedSlot in slots.Where(slot => !refreshableSlotIds.Contains(slot.Id)))
                {
                    TrackSlotTargets(preservedSlot, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                    RegisterActualType(actualTypeCounts, preservedSlot.ObjectiveTypeEnum);
                }

                var refreshedCount = 0;
                foreach (var slot in refreshableSlots)
                {
                    var minimumRarity = BountyReputationService.GetMinimumRarityForSlot(reputation, slot.Slot);
                    var forcedObjectiveType = GetFillObjectiveTypeForBoardMode(slot.BoardMode);
                    var slotPoolSubAreaId = zoneSubAreaId;
                    var slotScopeSubAreaId = scopeSubAreaId;
                    var slotMonsters = monsters;
                    var destinationSubAreaId = 0;
                    if (isWorldScope)
                    {
                        var destination = worldDestinations.Count > 0
                            ? worldDestinations[refreshedCount % worldDestinations.Count]
                            : slot.EffectiveSubAreaId;
                        if (destination > 0 && destination != zoneSubAreaId)
                        {
                            destinationSubAreaId = destination;
                            slotPoolSubAreaId = destination;
                            slotScopeSubAreaId = destination;
                            slotMonsters = GetMonstersInZone(destination);
                        }
                    }

                    var regenerated = GenerateSingleSlot(slot.CharacterId, slot.SubAreaId, slot.Slot, slotMonsters, expiresAt,
                        forcedRarity: minimumRarity > BountyRarity.Common ? minimumRarity : (BountyRarity?)null,
                        forcedObjectiveType: forcedObjectiveType,
                        reputationRank: reputationRank,
                        excludedMonsterIds: excludedMonsterIds,
                        excludedResourceIds: excludedResourceIds,
                        excludedResourceJobIds: excludedResourceJobIds,
                        excludedCraftIds: excludedCraftIds,
                        excludedCraftJobIds: excludedCraftJobIds,
                        excludedDungeonId: excludedDungeonId,
                        scopeSubAreaId: slotScopeSubAreaId,
                        boardMode: slot.BoardMode,
                        allowFallbackObjectiveTypes: !forcedObjectiveType.HasValue,
                        destinationSubAreaId: destinationSubAreaId);
                    if (regenerated == null)
                        continue;

                    ApplyContractKind(regenerated, reputation, slot.Slot);

                    var boardModeForLimit = slot.BoardMode ?? BountyBoardMode.Mixed;
                    if (GetTypeCount(actualTypeCounts, regenerated.ObjectiveTypeEnum) >= GetMaxContractsPerBoard(regenerated.ObjectiveTypeEnum, boardModeForLimit))
                    {
                        var replacement = GenerateUnderrepresentedSlot(slot.CharacterId, slot.SubAreaId, slot.Slot,
                            monsters, expiresAt, regenerated.Rarity, actualTypeCounts, excludedMonsterIds,
                            excludedResourceIds, excludedCraftIds, excludedCraftJobIds, excludedDungeonId,
                            excludedResourceJobIds,
                            scopeSubAreaId);
                        if (replacement != null)
                        {
                            regenerated = replacement;
                            regenerated.BoardMode = slot.BoardMode;
                            ApplyContractKind(regenerated, reputation, slot.Slot);
                        }
                    }

                    ApplySlotData(slot, regenerated);
                    ExecuteDb(() => Database.Update(slot));
                    PersistPendingPvpTarget(slot);
                    TrackSlotTargets(slot, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                    RegisterActualType(actualTypeCounts, slot.ObjectiveTypeEnum);
                    refreshedCount++;
                }

                if (refreshedCount == 0)
                {
                    result = BountyRefreshResult.Failed("Aucune nouvelle offre n'a pu etre generee.", cost, zoneLevel);
                    return false;
                }

                if (rawCost > 0 && reputation.FreeRefreshCredits > 0)
                    BountyReputationService.TryConsumeFreeRefreshCredit(character, zoneSubAreaId, sendOverlay: false);
                else if (cost > 0)
                    character.Inventory.SubKamas(cost);

                state.RefreshCountSinceReset++;
                state.UpdatedAt = DateTime.UtcNow;
                SaveRefreshState(state);

                InvalidateCache(character.Id, zoneSubAreaId);
                var refreshedSlots = LoadOrCreateSlots(character, zoneSubAreaId, boardMode);
                SaveLastBoardSnapshot(character.Id, zoneSubAreaId, refreshedSlots);

                result = BountyRefreshResult.Successful(cost, zoneLevel, refreshedCount, state.RefreshCountSinceReset);
                BountyReputationService.SendCurrentZoneUiOverlay(character);
                Logger.Info("[BountySlotManager] Character {0} refreshed {1} bounty offer(s) in SubArea {2} for {3} kamas (refresh count={4}, reputation rank={5})",
                    character.Name, refreshedCount, zoneSubAreaId, cost, state.RefreshCountSinceReset, reputationRank);
                return true;
            }
        }

        /// <summary>
        /// Get all active contracts (ACTIVE status) for a character
        /// </summary>
        public List<BountySlotRecord> GetActiveContracts(Character character)
        {
            var records = ExecuteDb(() => Database.Query<BountySlotRecord>(
                string.Format(BountySlotRelator.FetchActiveByCharacter, character.Id)
            ).ToList());

            return records;
        }

        /// <summary>
        /// Get a bounty slot by its ID
        /// </summary>
        public BountySlotRecord GetSlotById(int slotId)
        {
            return ExecuteDb(() => Database.Query<BountySlotRecord>(
                $"SELECT * FROM bounty_slots WHERE Id = {slotId}"
            ).FirstOrDefault());
        }

        /// <summary>
        /// Load existing slots or create new ones for a zone
        /// </summary>
        private List<BountySlotRecord> LoadOrCreateSlots(Character character, int subAreaId, BountyBoardMode? boardMode = null)
        {
            // SOLOFUS: world-scope boards keep their raw sub-area as storage zone.
            var zoneSubAreaId = ResolveBoardZoneSubAreaId(subAreaId);
            var cacheKey = GetCacheKey(character.Id, zoneSubAreaId, boardMode);

            // Try cache first
            if (_characterSlots.TryGetValue(cacheKey, out var cached))
            {
                if (cached.Count > 0 &&
                    !cached.Any(slot => slot == null || slot.Id <= 0) &&
                    !cached.Any(IsInvalidBoardModeObjectiveSlot))
                    return cached;

                _characterSlots.Remove(cacheKey);
            }
            lock (GetSlotLock(cacheKey))
            {
                if (_characterSlots.TryGetValue(cacheKey, out cached))
                {
                    if (cached.Count > 0 &&
                        !cached.Any(slot => slot == null || slot.Id <= 0) &&
                        !cached.Any(IsInvalidBoardModeObjectiveSlot))
                        return cached;

                    _characterSlots.Remove(cacheKey);
                }

                var reputation = BountyReputationService.GetProgress(character, zoneSubAreaId);
                var targetSlotCount = GetBoardSlotCountForMode(reputation.Rank, boardMode);
                var records = NormalizeSlots(LoadSlotsFromDb(character.Id, zoneSubAreaId, boardMode))
                    .Where(record => record.Slot < targetSlotCount)
                    .ToList();
                RepairInvalidSlots(character, zoneSubAreaId, records);

                if (records.Count == 0)
                {
                    records = GenerateNewSlots(character.Id, zoneSubAreaId, boardMode, character);
                }
                else if (records.Count < targetSlotCount)
                {
                    FillMissingSlots(character.Id, zoneSubAreaId, records, targetSlotCount, boardMode, character);
                }

                if (records.Count > 0)
                    _characterSlots[cacheKey] = records;
                return records;
            }
        }

        private object GetSlotLock(string cacheKey)
        {
            lock (_slotLocks)
            {
                if (!_slotLocks.TryGetValue(cacheKey, out var slotLock))
                {
                    slotLock = new object();
                    _slotLocks[cacheKey] = slotLock;
                }
                return slotLock;
            }
        }

        private List<BountySlotRecord> LoadSlotsFromDb(int characterId, int subAreaId, BountyBoardMode? boardMode = null)
        {
            var sql = string.Format(BountySlotRelator.FetchByCharacterAndZone, characterId, subAreaId);
            if (boardMode.HasValue)
                sql += " AND " + BuildBoardModeWhereClause(boardMode);

            var records = ExecuteDb(() => Database.Query<BountySlotRecord>(sql).ToList());
            if (boardMode == BountyBoardMode.Mixed && records.Any(record => record.BoardMode == BountyBoardMode.Mixed))
            {
                records = records
                    .Where(record => record.BoardMode == BountyBoardMode.Mixed ||
                                     (!record.BoardMode.HasValue && record.Status == BountySlotStatus.Active))
                    .ToList();
            }

            return records;
        }

        private void RepairInvalidSlots(Character character, int subAreaId, List<BountySlotRecord> records)
        {
            if (records == null || records.Count == 0)
                return;

            var invalidSlots = records
                .Where(IsInvalidSlotRepairCandidate)
                .Where(slot => IsInvalidBoardModeObjectiveSlot(slot) || IsInvalidItemObjectiveSlot(slot, character))
                .ToList();
            if (invalidSlots.Count == 0)
                return;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var isWorldScope = IsWorldScopeZone(subAreaId);
            foreach (var slot in invalidSlots)
            {
                Logger.Warn("[BountySlotManager] Regenerating invalid bounty slot Id={0} CharacterId={1} SubAreaId={2} Type={3} TargetId={4}",
                    slot.Id, character?.Id ?? 0, subAreaId, slot.ObjectiveTypeEnum, GetPrimaryTargetId(slot));
                if (isWorldScope)
                {
                    // Repair against the contract's own destination; if the slot has no
                    // destination (legacy row), draw a fresh one from the band.
                    var destinationSubAreaId = slot.ScopeSubAreaId > 0 &&
                                               !IsWorldScopeZone(slot.ScopeSubAreaId)
                        ? slot.ScopeSubAreaId
                        : ResolveWorldScopeDestinationSubAreaIds(character, subAreaId, 1)
                            .FirstOrDefault();
                    if (destinationSubAreaId <= 0)
                        continue;
                    var destinationMonsters = GetMonstersInZone(destinationSubAreaId);
                    RegenerateSlot(slot, destinationMonsters, expiresAt, destinationSubAreaId);
                    slot.SubAreaId = subAreaId;
                    continue;
                }

                var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
                var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
                RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);
            }
        }

        internal static bool IsInvalidSlotRepairCandidate(BountySlotRecord slot)
        {
            return slot != null && slot.Status != BountySlotStatus.Active;
        }

        private List<BountySlotRecord> NormalizeSlots(List<BountySlotRecord> records)
        {
            if (records.Count == 0)
            {
                return records;
            }

            var normalized = records
                .GroupBy(record => GetBoardModeKey(record.BoardMode) + ":" + record.Slot)
                .Select(group => group.OrderByDescending(record => record.Id).First())
                .OrderBy(record => GetBoardModeKey(record.BoardMode))
                .ThenBy(record => record.Slot)
                .ToList();

            if (normalized.Count != records.Count)
            {
                Logger.Warn("[BountySlotManager] Dedup slots: {0} -> {1} for CharacterId={2} SubAreaId={3}",
                    records.Count, normalized.Count, records[0].CharacterId, records[0].SubAreaId);
            }

            return normalized;
        }

        private bool IsInvalidItemObjectiveSlot(BountySlotRecord slot, Character character = null)
        {
            if (slot == null)
                return false;

            // SOLOFUS: validate zone-keyed objectives against the contract's effective
            // (destination) sub-area, not the board storage zone.
            var objectiveSubAreaId = slot.EffectiveSubAreaId;
            var targetId = GetPrimaryTargetId(slot);
            switch (slot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                    return !BountyZoneItemsResolver.Instance.IsValidHarvestableItem(targetId)
                        || (character != null && !CanCharacterHarvestItem(character, objectiveSubAreaId, targetId));

                case BountyObjectiveType.CraftItems:
                    return !BountyZoneItemsResolver.Instance.IsValidCraftableItem(targetId, objectiveSubAreaId)
                        || (character != null && !CraftSupplyCatalog.CanOffer(character, slot))
                        || IsCraftObjectiveFarFromBestAvailable(objectiveSubAreaId, targetId, character);

                default:
                    return false;
            }
        }

        internal static bool IsInvalidBoardModeObjectiveSlot(BountySlotRecord slot)
        {
            if (slot == null || !slot.BoardMode.HasValue || slot.BoardMode.Value == BountyBoardMode.Mixed)
                return false;

            return !IsObjectiveAllowedForBoardMode(slot.BoardMode.Value, slot.ObjectiveTypeEnum);
        }

        internal static bool IsObjectiveAllowedForBoardMode(BountyBoardMode mode, BountyObjectiveType objectiveType)
        {
            switch (mode)
            {
                case BountyBoardMode.Hunting:
                    return objectiveType == BountyObjectiveType.DefeatMonsters ||
                           objectiveType == BountyObjectiveType.DefeatDungeon;
                case BountyBoardMode.Gathering:
                    return objectiveType == BountyObjectiveType.HarvestItems;
                case BountyBoardMode.Crafting:
                    return objectiveType == BountyObjectiveType.CraftItems;
                case BountyBoardMode.PvP:
                    return IsWarBountyObjective(objectiveType);
                default:
                    return true;
            }
        }

        private static int GetPrimaryTargetId(BountySlotRecord slot)
        {
            return slot?.Targets != null && slot.Targets.Count > 0
                ? slot.Targets[0].MonsterId
                : slot?.TargetId ?? 0;
        }

        private void FillMissingSlots(int characterId, int subAreaId, List<BountySlotRecord> records, int targetSlotCount,
            BountyBoardMode? boardMode = null, Character knownCharacter = null)
        {
            var areaId = GetAreaIdFromSubArea(subAreaId);
            var reputation = BountyReputationService.GetProgress(characterId, areaId);
            var character = knownCharacter ?? World.Instance.GetCharacter(characterId);
            var isWorldScope = IsWorldScopeZone(subAreaId);
            var worldDestinations = isWorldScope
                ? ResolveWorldScopeDestinationSubAreaIds(character, subAreaId, targetSlotCount)
                : new List<int>();
            var scopeSubAreaId = isWorldScope ? 0 : ResolveBountyPoolSubAreaId(subAreaId, character);
            var existingSlotNumbers = new HashSet<int>(records.Select(record => record.Slot));
            var worldDestinationCursor = 0;
            for (int i = 0; i < targetSlotCount; i++)
            {
                if (!existingSlotNumbers.Contains(i))
                {
                    var minRarity = BountyReputationService.GetMinimumRarityForSlot(reputation, i);
                    var forcedObjectiveType = GetFillObjectiveTypeForBoardMode(boardMode);
                    var destinationSubAreaId = 0;
                    List<int> destinationMonsters = null;
                    if (isWorldScope && worldDestinations.Count > 0)
                    {
                        destinationSubAreaId = worldDestinations[worldDestinationCursor % worldDestinations.Count];
                        worldDestinationCursor++;
                        destinationMonsters = GetMonstersInZone(destinationSubAreaId);
                        scopeSubAreaId = destinationSubAreaId;
                    }

                    var newSlot = GenerateSingleSlot(characterId, subAreaId, i,
                        monsters: destinationMonsters,
                        forcedRarity: minRarity > BountyRarity.Common ? minRarity : (BountyRarity?)null,
                        forcedObjectiveType: forcedObjectiveType,
                        reputationRank: reputation.Rank,
                        scopeSubAreaId: scopeSubAreaId,
                        boardMode: boardMode,
                        allowFallbackObjectiveTypes: !forcedObjectiveType.HasValue,
                        destinationSubAreaId: destinationSubAreaId);
                    if (newSlot != null)
                    {
                        ApplyContractKind(newSlot, reputation, i);
                        if (!TryInsertSlot(newSlot, records))
                        {
                            var existing = GetExistingSlot(characterId, subAreaId, i, boardMode);
                            if (existing != null)
                            {
                                records.Add(existing);
                            }
                        }
                    }
                }
            }
        }

        private bool TryInsertSlot(BountySlotRecord slot, List<BountySlotRecord> records)
        {
            try
            {
                ExecuteDb(() => Database.Insert(slot));
                if (slot.Id <= 0)
                {
                    var persisted = GetExistingSlot(slot.CharacterId, slot.SubAreaId, slot.Slot, slot.BoardMode);
                    if (persisted == null || persisted.Id <= 0)
                    {
                        Logger.Error("[BountySlotManager] Insert left slot Id=0 CharacterId={0} SubAreaId={1} Slot={2}",
                            slot.CharacterId, slot.SubAreaId, slot.Slot);
                        return false;
                    }

                    slot.Id = persisted.Id;
                }

                PersistPendingPvpTarget(slot);
                records.Add(slot);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountySlotManager] Failed to insert slot CharacterId={0} SubAreaId={1} Slot={2}",
                    slot.CharacterId, slot.SubAreaId, slot.Slot);
                return false;
            }
        }

        private BountySlotRecord GetExistingSlot(int characterId, int subAreaId, int slotIndex, BountyBoardMode? boardMode = null)
        {
            var sql = $"SELECT * FROM bounty_slots WHERE CharacterId = {characterId} AND SubAreaId = {subAreaId} AND Slot = {slotIndex}";
            if (boardMode.HasValue)
                sql += " AND " + BuildBoardModeWhereClause(boardMode);
            sql += " ORDER BY Id DESC LIMIT 1";

            return ExecuteDb(() => Database.Query<BountySlotRecord>(sql).FirstOrDefault());
        }

        private LastBoardSnapshot GetLastBoardSnapshot(int characterId, int subAreaId)
        {
            var key = $"{characterId}_{subAreaId}";
            _lastBoardSnapshots.TryGetValue(key, out var snapshot);
            return snapshot;
        }

        private void SaveLastBoardSnapshot(int characterId, int subAreaId, List<BountySlotRecord> slots)
        {
            var snapshot = new LastBoardSnapshot { GeneratedAt = DateTime.UtcNow };

            foreach (var slot in slots)
            {
                if (slot == null) continue;

                snapshot.ObjectiveTypes.Add(slot.ObjectiveTypeEnum);

                switch (slot.ObjectiveTypeEnum)
                {
                    case BountyObjectiveType.DefeatMonsters:
                        foreach (var target in slot.Targets)
                            snapshot.MonsterIds.Add(target.MonsterId);
                        break;
                    case BountyObjectiveType.HarvestItems:
                        foreach (var target in slot.Targets)
                        {
                            snapshot.ResourceItemIds.Add(target.MonsterId);
                            foreach (var jobId in ResolveHarvestJobIds(slot.SubAreaId, target.MonsterId))
                                snapshot.ResourceJobIds.Add(jobId);
                        }
                        break;
                    case BountyObjectiveType.CraftItems:
                        foreach (var target in slot.Targets)
                        {
                            snapshot.CraftItemIds.Add(target.MonsterId);
                            var jobId = ResolveCraftJobId(target.MonsterId);
                            if (jobId > 0)
                                snapshot.CraftJobIds.Add(jobId);
                        }
                        break;
                    case BountyObjectiveType.DefeatDungeon:
                        if (slot.Targets.Count > 0)
                            snapshot.DungeonId = slot.Targets[0].MonsterId;
                        break;
                }
            }

            var key = $"{characterId}_{subAreaId}";
            _lastBoardSnapshots[key] = snapshot;
        }

        private void TrackSlotTargets(BountySlotRecord slot,
            HashSet<int> excludedMonsterIds, HashSet<int> excludedResourceIds,
            HashSet<int> excludedCraftIds, ref int excludedDungeonId,
            HashSet<int> excludedCraftJobIds = null,
            HashSet<int> excludedResourceJobIds = null)
        {
            if (slot == null) return;

            switch (slot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.DefeatMonsters:
                    foreach (var target in slot.Targets)
                        excludedMonsterIds.Add(target.MonsterId);
                    break;
                case BountyObjectiveType.HarvestItems:
                    foreach (var target in slot.Targets)
                    {
                        excludedResourceIds.Add(target.MonsterId);
                        foreach (var jobId in ResolveHarvestJobIds(slot.SubAreaId, target.MonsterId))
                            excludedResourceJobIds?.Add(jobId);
                    }
                    break;
                case BountyObjectiveType.CraftItems:
                    foreach (var target in slot.Targets)
                    {
                        excludedCraftIds.Add(target.MonsterId);
                        var jobId = ResolveCraftJobId(target.MonsterId);
                        if (jobId > 0)
                            excludedCraftJobIds?.Add(jobId);
                    }
                    break;
                case BountyObjectiveType.DefeatDungeon:
                    if (slot.Targets.Count > 0)
                        excludedDungeonId = slot.Targets[0].MonsterId;
                    break;
            }
        }

        private void ApplyMinimumQualityGuarantee(List<BountySlotRecord> slots, bool persist = true)
        {
            if (slots.Count != SLOTS_PER_ZONE)
                return;

            if (!slots.All(s => s.Rarity == BountyRarity.Common))
                return;

            var targetIndex = Rng.Next(slots.Count);
            var targetSlot = slots[targetIndex];

            var oldRarity = targetSlot.Rarity;
            var newRarity = Rng.Next(100) < 75
                ? BountyRarity.Rare
                : BountyRarity.Epic;

            targetSlot.Rarity = newRarity;
            targetSlot.TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(newRarity);

            switch (targetSlot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.DefeatMonsters:
                    var (minKills, maxKills) = BountySlotRecord.GetKillRangeForRarity(newRarity);
                    foreach (var target in targetSlot.Targets)
                        target.TargetCount = Rng.Next(minKills, maxKills + 1);
                    targetSlot.SyncTargetsToJson();
                    targetSlot.DisplayName = UpdateDisplayNameRarity(targetSlot.DisplayName, oldRarity, newRarity);
                    break;
                case BountyObjectiveType.HarvestItems:
                    RerollGatheringTargetCounts(targetSlot, newRarity);
                    targetSlot.SyncTargetsToJson();
                    targetSlot.DisplayName = UpdateDisplayNameRarity(targetSlot.DisplayName, oldRarity, newRarity);
                    break;
                case BountyObjectiveType.CraftItems:
                    // A rarity upgrade changes the reward, not the already bounded workload.
                    if (targetSlot.Targets.Count > 0)
                        targetSlot.Targets[0].TargetCount = targetSlot.TargetCount;
                    targetSlot.SyncTargetsToJson();
                    targetSlot.DisplayName = UpdateDisplayNameRarity(targetSlot.DisplayName, oldRarity, newRarity);
                    break;
                case BountyObjectiveType.DefeatDungeon:
                    // Dungeon is Legendary-only; convert to monster slot instead
                    var monsters = GetMonstersInZone(targetSlot.SubAreaId);
                    var regenerated = GenerateMonsterSlot(targetSlot.CharacterId, targetSlot.SubAreaId,
                        targetSlot.Slot, monsters, newRarity, targetSlot.ExpiresAt);
                    if (regenerated != null)
                    {
                        ApplyRewardScope(regenerated, targetSlot.ScopeSubAreaId);
                        targetSlot.ObjectiveType = regenerated.ObjectiveType;
                        targetSlot.Targets = regenerated.Targets;
                        targetSlot.TargetCount = regenerated.TargetCount;
                        targetSlot.DisplayName = regenerated.DisplayName;
                        targetSlot.ScopeSubAreaId = regenerated.ScopeSubAreaId;
                        targetSlot.EffectiveZoneLevel = regenerated.EffectiveZoneLevel;
                    }
                    break;
            }

            if (persist)
                ExecuteDb(() => Database.Update(targetSlot));

            Logger.Debug("[BountySlotManager] Minimum quality guarantee: upgraded slot {0} from Common to {1}",
                targetSlot.Slot, newRarity);
        }

        private string UpdateDisplayNameRarity(string displayName, BountyRarity oldRarity, BountyRarity newRarity)
        {
            if (string.IsNullOrEmpty(displayName))
                return displayName;

            var oldPrefix = GetRarityPrefix(oldRarity);
            var newPrefix = GetRarityPrefix(newRarity);

            if (!string.IsNullOrEmpty(oldPrefix) && displayName.StartsWith(oldPrefix))
                return newPrefix + displayName.Substring(oldPrefix.Length);

            // If old was Common (no prefix), just prepend the new prefix
            if (string.IsNullOrEmpty(oldPrefix) && !string.IsNullOrEmpty(newPrefix))
                return newPrefix + displayName;

            return displayName;
        }

        private void CleanupStaleLastBoardSnapshots()
        {
            var cutoff = DateTime.UtcNow.AddHours(-3);
            var staleKeys = _lastBoardSnapshots
                .Where(kvp => kvp.Value.GeneratedAt < cutoff)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in staleKeys)
                _lastBoardSnapshots.Remove(key);

            if (staleKeys.Count > 0)
                Logger.Debug("[BountySlotManager] Purged {0} stale last-board snapshots", staleKeys.Count);
        }

        /// <summary>
        /// Generate new bounty slots for a zone
        /// </summary>
        private List<BountySlotRecord> GenerateNewSlots(int characterId, int subAreaId, BountyBoardMode? boardMode = null,
            Character knownCharacter = null)
        {
            var slots = new List<BountySlotRecord>();
            var character = knownCharacter ?? World.Instance.GetCharacter(characterId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
            var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
            var hasHarvestables = character != null
                ? HasHarvestableItemsForCharacter(character, subAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId).Count > 0;
            var hasCraftables = character != null
                ? HasCraftableItemsForCharacter(character, subAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId).Count > 0;
            var hasDungeon = HasDungeonInZone(subAreaId, scopeSubAreaId);

            var effectiveBoardMode = boardMode ?? BountyBoardMode.Mixed;
            if (IsWorldScopeZone(subAreaId) && effectiveBoardMode != BountyBoardMode.PvP)
            {
                // SOLOFUS: city boards have no local pool — their slots are generated
                // from destination sub-areas across the World of the Twelve. War keeps
                // its own rules and never routes through world scope.
                return GenerateWorldScopeSlots(characterId, subAreaId, boardMode, effectiveBoardMode, character);
            }

            if (effectiveBoardMode != BountyBoardMode.PvP &&
                monsters.Count == 0 && !hasHarvestables && !hasCraftables && !hasDungeon)
            {
                Logger.Debug("[BountySlotManager] No objectives in SubArea {0}, cannot generate bounties", subAreaId);
                return slots;
            }

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var lastBoard = GetLastBoardSnapshot(characterId, subAreaId);
            var reputation = character != null
                ? BountyReputationService.GetProgress(character, subAreaId)
                : BountyReputationService.GetProgress(characterId, GetAreaIdFromSubArea(subAreaId));
            var reputationRank = reputation.Rank;
            var targetSlotCount = GetBoardSlotCountForMode(reputationRank, boardMode);

            // Step 1: Roll rarities for all slots
            var rarities = new BountyRarity[targetSlotCount];
            for (int i = 0; i < targetSlotCount; i++)
                rarities[i] = BountyReputationService.RollRarity(Rng, reputationRank);
            BountyReputationService.ApplyBoardRarityGuarantees(rarities, reputation);

            if (effectiveBoardMode != BountyBoardMode.Mixed)
            {
                GenerateTargetedBoardSlots(characterId, subAreaId, slots, boardMode, effectiveBoardMode, rarities,
                    reputation, expiresAt, monsters, hasHarvestables, hasCraftables, hasDungeon, scopeSubAreaId);

                ApplyMinimumQualityGuarantee(slots);
                SaveLastBoardSnapshot(characterId, subAreaId, slots);
                Logger.Debug("[BountySlotManager] Generated {0} targeted bounty slots for Character {1} in SubArea {2} mode={3}",
                    slots.Count, characterId, subAreaId, effectiveBoardMode);
                return slots;
            }

            // Step 2: Select objective types with anti-repeat
            var objectiveTypes = new BountyObjectiveType[targetSlotCount];
            var typeCounts = new Dictionary<BountyObjectiveType, int>();
            for (int i = 0; i < targetSlotCount; i++)
            {
                var weights = GetWeightsForRarity(rarities[i], hasDungeon);

                // Strip unavailable types
                weights.ExcludeType(BountyObjectiveType.HarvestItems);
                if (!hasCraftables) weights.ExcludeType(BountyObjectiveType.CraftItems);
                if (monsters.Count == 0) weights.ExcludeType(BountyObjectiveType.DefeatMonsters);

                // Enforce max-2-same-type constraint
                foreach (var kvp in typeCounts)
                {
                    if (kvp.Value >= GetMaxContractsPerBoard(kvp.Key))
                        weights.ExcludeType(kvp.Key);
                }

                // If slots 0 and 1 are same type, exclude it for slot 2
                if (i == 2 && objectiveTypes[0] == objectiveTypes[1])
                    weights.ExcludeType(objectiveTypes[0]);

                var selectedType = weights.Roll(Rng);
                objectiveTypes[i] = selectedType;

                typeCounts.TryGetValue(selectedType, out var currentCount);
                typeCounts[selectedType] = currentCount + 1;
            }

            // Step 3: Generate each slot with cross-slot target exclusions
            var excludedMonsterIds = new HashSet<int>();
            var excludedResourceIds = new HashSet<int>();
            var excludedResourceJobIds = new HashSet<int>();
            var excludedCraftIds = new HashSet<int>();
            var excludedCraftJobIds = new HashSet<int>();
            var excludedDungeonId = 0;
            var actualTypeCounts = new Dictionary<BountyObjectiveType, int>();

            // Augment exclusions with last-board targets
            if (lastBoard != null)
            {
                foreach (var mid in lastBoard.MonsterIds)
                    excludedMonsterIds.Add(mid);
                foreach (var rid in lastBoard.ResourceItemIds)
                    excludedResourceIds.Add(rid);
                foreach (var jobId in lastBoard.ResourceJobIds)
                    excludedResourceJobIds.Add(jobId);
                foreach (var cid in lastBoard.CraftItemIds)
                    excludedCraftIds.Add(cid);
                foreach (var jobId in lastBoard.CraftJobIds)
                    excludedCraftJobIds.Add(jobId);
                if (lastBoard.DungeonId != 0)
                    excludedDungeonId = lastBoard.DungeonId;
            }

            for (int i = 0; i < targetSlotCount; i++)
            {
                var slot = GenerateSingleSlot(characterId, subAreaId, i, monsters, expiresAt,
                    forcedRarity: rarities[i],
                    forcedObjectiveType: objectiveTypes[i],
                    excludedMonsterIds: excludedMonsterIds,
                    excludedResourceIds: excludedResourceIds,
                    excludedResourceJobIds: excludedResourceJobIds,
                    excludedCraftIds: excludedCraftIds,
                    excludedCraftJobIds: excludedCraftJobIds,
                    excludedDungeonId: excludedDungeonId,
                    scopeSubAreaId: scopeSubAreaId,
                    boardMode: boardMode);

                if (slot != null && GetTypeCount(actualTypeCounts, slot.ObjectiveTypeEnum) >= GetMaxContractsPerBoard(slot.ObjectiveTypeEnum))
                {
                    var replacement = GenerateUnderrepresentedSlot(characterId, subAreaId, i, monsters, expiresAt,
                        rarities[i], actualTypeCounts, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, excludedCraftJobIds, excludedDungeonId, excludedResourceJobIds,
                        scopeSubAreaId);
                    if (replacement != null)
                    {
                        slot = replacement;
                        if (boardMode.HasValue)
                            slot.BoardMode = boardMode.Value;
                    }
                }

                if (slot != null)
                {
                    ApplyContractKind(slot, reputation, i);
                    TrackSlotTargets(slot, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                    RegisterActualType(actualTypeCounts, slot.ObjectiveTypeEnum);

                    if (!TryInsertSlot(slot, slots))
                    {
                        var existing = GetExistingSlot(characterId, subAreaId, i, boardMode);
                        if (existing != null)
                            slots.Add(existing);
                    }
                }
            }

            // Step 4: Minimum quality guarantee
            ApplyMinimumQualityGuarantee(slots);

            // Step 5: Save last board snapshot
            SaveLastBoardSnapshot(characterId, subAreaId, slots);

            Logger.Debug("[BountySlotManager] Generated {0} bounty slots for Character {1} in SubArea {2}",
                slots.Count, characterId, subAreaId);

            return slots;
        }

        /// <summary>
        /// SOLOFUS: destination diversity for world-scope boards — one preferred
        /// sub-area per distinct area (randomized), then filler from the remaining
        /// band candidates so every card can name a different destination.
        /// </summary>
        private List<int> ResolveWorldScopeDestinationSubAreaIds(Character character, int boardSubAreaId,
            int destinationCount)
        {
            var candidateIds = BuildWorldScopeCandidateSubAreaIds(character);
            if (candidateIds.Count == 0)
                return new List<int>();

            var preferred = candidateIds
                .GroupBy(GetAreaIdFromSubArea)
                .Select(group => group.OrderBy(_ => Rng.Next()).First())
                .OrderBy(_ => Rng.Next())
                .ToList();

            var result = new List<int>();
            foreach (var candidateId in preferred)
            {
                if (result.Count >= Math.Max(1, destinationCount))
                    break;
                result.Add(candidateId);
            }

            if (result.Count < destinationCount)
            {
                result.AddRange(candidateIds
                    .Where(id => !result.Contains(id))
                    .OrderBy(_ => Rng.Next())
                    .Take(destinationCount - result.Count));
            }

            return result;
        }

        private List<BountySlotRecord> GenerateWorldScopeSlots(int characterId, int subAreaId,
            BountyBoardMode? persistedBoardMode, BountyBoardMode effectiveBoardMode, Character knownCharacter = null)
        {
            var slots = new List<BountySlotRecord>();
            var character = knownCharacter ?? World.Instance.GetCharacter(characterId);
            var destinations = ResolveWorldScopeDestinationSubAreaIds(character, subAreaId, CONTRACTS_PER_CATEGORY_BOARD);
            if (destinations.Count == 0)
            {
                Logger.Debug("[BountySlotManager] World-scope board SubArea {0}: no destination in level band", subAreaId);
                return slots;
            }

            // Gathering has no allowed objective types, so the loop below naturally
            // yields nothing. War never reaches world scope (see GenerateNewSlots).
            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var reputation = character != null
                ? BountyReputationService.GetProgress(character, subAreaId)
                : BountyReputationService.GetProgress(characterId, GetAreaIdFromSubArea(subAreaId));
            var reputationRank = reputation.Rank;
            var targetSlotCount = GetBoardSlotCountForMode(reputationRank, persistedBoardMode);

            var rarities = new BountyRarity[targetSlotCount];
            for (int i = 0; i < targetSlotCount; i++)
                rarities[i] = BountyReputationService.RollRarity(Rng, reputationRank);
            BountyReputationService.ApplyBoardRarityGuarantees(rarities, reputation);

            var excludedMonsterIds = new HashSet<int>();
            var excludedCraftIds = new HashSet<int>();
            var excludedCraftJobIds = new HashSet<int>();
            var excludedDungeonId = 0;
            var lastBoard = GetLastBoardSnapshot(characterId, subAreaId);
            if (lastBoard != null)
            {
                foreach (var monsterId in lastBoard.MonsterIds)
                    excludedMonsterIds.Add(monsterId);
                foreach (var craftItemId in lastBoard.CraftItemIds)
                    excludedCraftIds.Add(craftItemId);
                foreach (var craftJobId in lastBoard.CraftJobIds)
                    excludedCraftJobIds.Add(craftJobId);
            }

            for (var i = 0; i < targetSlotCount; i++)
            {
                var destinationSubAreaId = destinations[i % destinations.Count];
                var destinationMonsters = GetMonstersInZone(destinationSubAreaId);
                var destinationCraftables = character != null
                    ? GetCraftableItemsForCharacter(character, destinationSubAreaId)
                    : BountyZoneItemsResolver.Instance.GetBountyCraftableItems(destinationSubAreaId);

                var allowedTypes = GetAllowedObjectiveTypesForBoardMode(effectiveBoardMode, rarities[i],
                        destinationMonsters.Count > 0, false, destinationCraftables.Count > 0,
                        HasDungeonInZone(destinationSubAreaId))
                    .Where(type => GetTypeCount(CountTypes(slots), type) < GetMaxContractsPerBoard(type, effectiveBoardMode))
                    .OrderBy(_ => Rng.Next())
                    .ToList();

                BountySlotRecord slot = null;
                foreach (var candidateType in allowedTypes)
                {
                    slot = GenerateSingleSlot(characterId, subAreaId, i,
                        monsters: destinationMonsters,
                        expiresAt: expiresAt,
                        forcedRarity: rarities[i],
                        forcedObjectiveType: candidateType,
                        excludedMonsterIds: excludedMonsterIds,
                        excludedCraftIds: excludedCraftIds,
                        excludedCraftJobIds: excludedCraftJobIds,
                        reputationRank: reputationRank,
                        scopeSubAreaId: destinationSubAreaId,
                        boardMode: persistedBoardMode,
                        allowFallbackObjectiveTypes: false,
                        destinationSubAreaId: destinationSubAreaId);
                    if (slot != null)
                        break;
                }

                if (slot == null)
                    continue;

                ApplyContractKind(slot, reputation, i);
                TrackSlotTargets(slot, excludedMonsterIds, new HashSet<int>(), new HashSet<int>(),
                    ref excludedDungeonId, excludedCraftJobIds, new HashSet<int>());
                if (!TryInsertSlot(slot, slots))
                {
                    var existing = GetExistingSlot(characterId, subAreaId, i, persistedBoardMode);
                    if (existing != null)
                        slots.Add(existing);
                }
            }

            SaveLastBoardSnapshot(characterId, subAreaId, slots);
            Logger.Debug("[BountySlotManager] Generated {0} world-scope slots for Character {1} on board SubArea {2}",
                slots.Count, characterId, subAreaId);
            return slots;
        }

        private Dictionary<BountyObjectiveType, int> CountTypes(List<BountySlotRecord> slots)
        {
            var counts = new Dictionary<BountyObjectiveType, int>();
            foreach (var slot in slots)
            {
                if (slot == null)
                    continue;
                counts.TryGetValue(slot.ObjectiveTypeEnum, out var current);
                counts[slot.ObjectiveTypeEnum] = current + 1;
            }
            return counts;
        }

        private void GenerateTargetedBoardSlots(int characterId, int subAreaId, List<BountySlotRecord> slots,
            BountyBoardMode? persistedBoardMode, BountyBoardMode effectiveBoardMode, BountyRarity[] rarities,
            BountyReputationProgress reputation, DateTime expiresAt, List<int> monsters,
            bool hasHarvestables, bool hasCraftables, bool hasDungeon, int scopeSubAreaId)
        {
            var excludedMonsterIds = new HashSet<int>();
            var excludedResourceIds = new HashSet<int>();
            var excludedResourceJobIds = new HashSet<int>();
            var excludedCraftIds = new HashSet<int>();
            var excludedCraftJobIds = new HashSet<int>();
            var excludedDungeonId = 0;
            var actualTypeCounts = new Dictionary<BountyObjectiveType, int>();

            for (var i = 0; i < rarities.Length; i++)
            {
                var candidates = GetAllowedObjectiveTypesForBoardMode(effectiveBoardMode, rarities[i],
                        monsters != null && monsters.Count > 0, hasHarvestables, hasCraftables, hasDungeon)
                    .Where(type => GetTypeCount(actualTypeCounts, type) < GetMaxContractsPerBoard(type, effectiveBoardMode))
                    .OrderBy(_ => Rng.Next())
                    .ToList();

                BountySlotRecord slot = null;
                foreach (var candidate in candidates)
                {
                    slot = GenerateSingleSlot(characterId, subAreaId, i, monsters, expiresAt,
                        forcedRarity: rarities[i],
                        forcedObjectiveType: candidate,
                        excludedMonsterIds: excludedMonsterIds,
                        excludedResourceIds: excludedResourceIds,
                        excludedResourceJobIds: excludedResourceJobIds,
                        excludedCraftIds: excludedCraftIds,
                        excludedCraftJobIds: excludedCraftJobIds,
                        excludedDungeonId: excludedDungeonId,
                        scopeSubAreaId: scopeSubAreaId,
                        boardMode: persistedBoardMode,
                        allowFallbackObjectiveTypes: false);

                    if (slot != null)
                        break;
                }

                if (slot == null)
                    continue;

                ApplyContractKind(slot, reputation, i);
                TrackSlotTargets(slot, excludedMonsterIds, excludedResourceIds,
                    excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                RegisterActualType(actualTypeCounts, slot.ObjectiveTypeEnum);

                if (!TryInsertSlot(slot, slots))
                {
                    var existing = GetExistingSlot(characterId, subAreaId, i, persistedBoardMode);
                    if (existing != null)
                        slots.Add(existing);
                }
            }
        }

        public List<List<BountySlotRecord>> PreviewZoneShuffle(Character character, int subAreaId, int boardCount)
        {
            var previews = new List<List<BountySlotRecord>>();
            if (character == null || subAreaId <= 0)
                return previews;

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(zoneSubAreaId, character);
            var monsters = GetMonstersInZone(zoneSubAreaId, scopeSubAreaId);
            var hasHarvestables = HasHarvestableItemsForCharacter(character, zoneSubAreaId);
            var hasCraftables = HasCraftableItemsForCharacter(character, zoneSubAreaId);
            var hasDungeon = HasDungeonInZone(zoneSubAreaId, scopeSubAreaId);
            if (monsters.Count == 0 && !hasHarvestables && !hasCraftables && !hasDungeon)
                return previews;

            var safeBoardCount = Math.Max(1, Math.Min(20, boardCount));
            for (var boardIndex = 0; boardIndex < safeBoardCount; boardIndex++)
            {
                previews.Add(GeneratePreviewBoard(character.Id, zoneSubAreaId, monsters,
                    hasHarvestables, hasCraftables, hasDungeon, scopeSubAreaId));
            }

            return previews;
        }

        private List<BountySlotRecord> GeneratePreviewBoard(int characterId, int subAreaId, List<int> monsters,
            bool hasHarvestables, bool hasCraftables, bool hasDungeon, int scopeSubAreaId = 0)
        {
            var slots = new List<BountySlotRecord>();
            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var typeCounts = new Dictionary<BountyObjectiveType, int>();
            var reputation = BountyReputationService.GetProgress(characterId, GetAreaIdFromSubArea(subAreaId));
            var reputationRank = reputation.Rank;
            var targetSlotCount = BountyReputationService.GetBoardSlotCount(reputationRank);
            var rarities = new BountyRarity[targetSlotCount];
            var objectiveTypes = new BountyObjectiveType[targetSlotCount];

            for (var i = 0; i < targetSlotCount; i++)
                rarities[i] = BountyReputationService.RollRarity(Rng, reputationRank);
            BountyReputationService.ApplyBoardRarityGuarantees(rarities, reputation);

            for (var i = 0; i < targetSlotCount; i++)
            {
                var weights = GetWeightsForRarity(rarities[i], hasDungeon);
                weights.ExcludeType(BountyObjectiveType.HarvestItems);
                if (!hasCraftables) weights.ExcludeType(BountyObjectiveType.CraftItems);
                if (monsters.Count == 0) weights.ExcludeType(BountyObjectiveType.DefeatMonsters);

                foreach (var kvp in typeCounts)
                {
                    if (kvp.Value >= GetMaxContractsPerBoard(kvp.Key))
                        weights.ExcludeType(kvp.Key);
                }

                if (i == 2 && objectiveTypes[0] == objectiveTypes[1])
                    weights.ExcludeType(objectiveTypes[0]);

                var selectedType = weights.Roll(Rng);
                objectiveTypes[i] = selectedType;
                typeCounts.TryGetValue(selectedType, out var currentCount);
                typeCounts[selectedType] = currentCount + 1;
            }

            var excludedMonsterIds = new HashSet<int>();
            var excludedResourceIds = new HashSet<int>();
            var excludedResourceJobIds = new HashSet<int>();
            var excludedCraftIds = new HashSet<int>();
            var excludedCraftJobIds = new HashSet<int>();
            var excludedDungeonId = 0;
            var actualTypeCounts = new Dictionary<BountyObjectiveType, int>();

            for (var i = 0; i < targetSlotCount; i++)
            {
                var slot = GenerateSingleSlot(characterId, subAreaId, i, monsters, expiresAt,
                    forcedRarity: rarities[i],
                    forcedObjectiveType: objectiveTypes[i],
                    excludedMonsterIds: excludedMonsterIds,
                    excludedResourceIds: excludedResourceIds,
                    excludedResourceJobIds: excludedResourceJobIds,
                    excludedCraftIds: excludedCraftIds,
                    excludedCraftJobIds: excludedCraftJobIds,
                    excludedDungeonId: excludedDungeonId,
                    scopeSubAreaId: scopeSubAreaId);

                if (slot != null && GetTypeCount(actualTypeCounts, slot.ObjectiveTypeEnum) >= GetMaxContractsPerBoard(slot.ObjectiveTypeEnum))
                {
                    var replacement = GenerateUnderrepresentedSlot(characterId, subAreaId, i, monsters, expiresAt,
                        rarities[i], actualTypeCounts, excludedMonsterIds, excludedResourceIds,
                        excludedCraftIds, excludedCraftJobIds, excludedDungeonId, excludedResourceJobIds,
                        scopeSubAreaId);
                    if (replacement != null)
                        slot = replacement;
                }

                if (slot == null)
                    continue;

                ApplyContractKind(slot, reputation, i);
                TrackSlotTargets(slot, excludedMonsterIds, excludedResourceIds,
                    excludedCraftIds, ref excludedDungeonId, excludedCraftJobIds, excludedResourceJobIds);
                RegisterActualType(actualTypeCounts, slot.ObjectiveTypeEnum);
                slots.Add(slot);
            }

            ApplyMinimumQualityGuarantee(slots, persist: false);
            return slots;
        }

        /// <summary>
        /// Generate a single bounty slot with multi-target system
        /// </summary>
        private BountySlotRecord GenerateSingleSlot(int characterId, int subAreaId, int slotIndex,
            List<int> monsters = null, DateTime? expiresAt = null,
            BountyRarity? forcedRarity = null,
            BountyObjectiveType? forcedObjectiveType = null,
            HashSet<int> excludedMonsterIds = null,
            HashSet<int> excludedResourceIds = null,
            HashSet<int> excludedResourceJobIds = null,
            HashSet<int> excludedCraftIds = null,
            HashSet<int> excludedCraftJobIds = null,
            int excludedDungeonId = 0,
            int reputationRank = 0,
            int scopeSubAreaId = 0,
            BountyBoardMode? boardMode = null,
            bool allowFallbackObjectiveTypes = true,
            int destinationSubAreaId = 0)
        {
            // SOLOFUS: world-scope boards keep slot storage on the board's own zone
            // (subAreaId) while pools and reward scope resolve against the destination
            // sub-area the contract sends the player to.
            var poolSubAreaId = destinationSubAreaId > 0 ? destinationSubAreaId : subAreaId;

            if (monsters == null)
                monsters = GetMonstersInZone(poolSubAreaId, scopeSubAreaId);

            if (expiresAt == null)
                expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);

            var rarity = forcedRarity ?? BountyReputationService.RollRarity(Rng, reputationRank);
            BountyObjectiveType objectiveType;

            if (forcedObjectiveType.HasValue)
            {
                objectiveType = forcedObjectiveType.Value;
            }
            else if (boardMode == BountyBoardMode.PvP)
            {
                foreach (var candidate in GetWarBountyObjectiveTypes().OrderBy(_ => Rng.Next()))
                {
                    var warSlot = CreateSlotForObjective(candidate, characterId, poolSubAreaId, slotIndex,
                        monsters, rarity, expiresAt.Value,
                        excludedMonsterIds, excludedResourceIds, excludedResourceJobIds,
                        excludedCraftIds, excludedCraftJobIds, excludedDungeonId, scopeSubAreaId,
                        allowFallbackObjectiveTypes: false);
                    if (warSlot == null)
                        continue;

                    warSlot.BoardMode = BountyBoardMode.PvP;
                    return warSlot;
                }

                return null;
            }
            else
            {
                var hasDungeon = HasDungeonInZone(poolSubAreaId, scopeSubAreaId);
                objectiveType = RollObjectiveType(rarity, hasDungeon);
            }

            var slot = CreateSlotForObjective(objectiveType, characterId, poolSubAreaId, slotIndex,
                monsters, rarity, expiresAt.Value,
                excludedMonsterIds, excludedResourceIds, excludedResourceJobIds,
                excludedCraftIds, excludedCraftJobIds, excludedDungeonId, scopeSubAreaId,
                allowFallbackObjectiveTypes);

            if (slot != null && destinationSubAreaId > 0)
                slot.SubAreaId = subAreaId;

            if (slot != null && boardMode.HasValue)
                slot.BoardMode = boardMode.Value;

            return slot;
        }

        private ObjectiveWeights GetWeightsForRarity(BountyRarity rarity, bool hasDungeon)
        {
            switch (rarity)
            {
                case BountyRarity.Common:
                    return new ObjectiveWeights
                    {
                        DefeatMonsters = 1,
                        HarvestItems = 0,
                        CraftItems = 1
                    };

                case BountyRarity.Rare:
                    return new ObjectiveWeights
                    {
                        DefeatMonsters = 1,
                        HarvestItems = 0,
                        CraftItems = 1
                    };

                case BountyRarity.Epic:
                    return new ObjectiveWeights
                    {
                        DefeatMonsters = 1,
                        HarvestItems = 0,
                        CraftItems = 1
                    };

                case BountyRarity.Legendary:
                    if (hasDungeon)
                    {
                        return new ObjectiveWeights
                        {
                            DefeatMonsters = 1,
                            HarvestItems = 0,
                            CraftItems = 1,
                            DefeatDungeon = 1
                        };
                    }
                    else
                    {
                        return new ObjectiveWeights
                        {
                            DefeatMonsters = 1,
                            HarvestItems = 0,
                            CraftItems = 1
                        };
                    }

                default:
                    return new ObjectiveWeights
                    {
                        DefeatMonsters = 1,
                        HarvestItems = 0,
                        CraftItems = 1
                    };
            }
        }

        private BountyObjectiveType RollObjectiveType(BountyRarity rarity, bool hasDungeon)
        {
            var weights = GetWeightsForRarity(rarity, hasDungeon);
            return weights.Roll(Rng);
        }

        internal static IReadOnlyList<BountyObjectiveType> GetAllowedObjectiveTypesForBoardMode(BountyBoardMode mode,
            BountyRarity rarity, bool hasMonsters, bool hasHarvestables, bool hasCraftables, bool hasDungeon)
        {
            var types = new List<BountyObjectiveType>();
            switch (mode)
            {
                case BountyBoardMode.Hunting:
                    if (hasMonsters)
                        types.Add(BountyObjectiveType.DefeatMonsters);
                    if (hasDungeon && rarity == BountyRarity.Legendary)
                        types.Add(BountyObjectiveType.DefeatDungeon);
                    break;
                case BountyBoardMode.Gathering:
                    break;
                case BountyBoardMode.Crafting:
                    if (hasCraftables)
                        types.Add(BountyObjectiveType.CraftItems);
                    break;
                case BountyBoardMode.PvP:
                    types.Add(BountyObjectiveType.PvpHunt);
                    types.Add(BountyObjectiveType.PvpKolizeum1v1);
                    types.Add(BountyObjectiveType.PvpKolizeum3v3);
                    break;
                default:
                    if (hasMonsters)
                        types.Add(BountyObjectiveType.DefeatMonsters);
                    if (hasCraftables)
                        types.Add(BountyObjectiveType.CraftItems);
                    if (hasDungeon && rarity == BountyRarity.Legendary)
                        types.Add(BountyObjectiveType.DefeatDungeon);
                    break;
            }

            return types;
        }

        private BountySlotRecord CreateSlotForObjective(BountyObjectiveType objectiveType, int characterId, int subAreaId,
            int slotIndex, List<int> monsters, BountyRarity rarity, DateTime expiresAt,
            HashSet<int> excludedMonsterIds = null,
            HashSet<int> excludedResourceIds = null,
            HashSet<int> excludedResourceJobIds = null,
            HashSet<int> excludedCraftIds = null,
            HashSet<int> excludedCraftJobIds = null,
            int excludedDungeonId = 0,
            int scopeSubAreaId = 0,
            bool allowFallbackObjectiveTypes = true)
        {
            var slot = GenerateSlotByType(objectiveType, characterId, subAreaId, slotIndex, monsters, rarity, expiresAt,
                excludedMonsterIds, excludedResourceIds, excludedResourceJobIds,
                excludedCraftIds, excludedCraftJobIds, excludedDungeonId, scopeSubAreaId);
            if (slot != null)
            {
                ApplyRewardScope(slot, scopeSubAreaId);
                return slot;
            }

            if (!allowFallbackObjectiveTypes)
                return null;

            var fallbackTypes = new[] { BountyObjectiveType.DefeatMonsters, BountyObjectiveType.CraftItems, BountyObjectiveType.DefeatDungeon };
            foreach (var fallbackType in fallbackTypes)
            {
                if (fallbackType == objectiveType)
                    continue;

                slot = GenerateSlotByType(fallbackType, characterId, subAreaId, slotIndex, monsters, rarity, expiresAt,
                    excludedMonsterIds, excludedResourceIds, excludedResourceJobIds,
                    excludedCraftIds, excludedCraftJobIds, excludedDungeonId, scopeSubAreaId);
                if (slot != null)
                {
                    ApplyRewardScope(slot, scopeSubAreaId);
                    return slot;
                }
            }

            return null;
        }

        private static void ApplyRewardScope(BountySlotRecord slot, int scopeSubAreaId)
        {
            if (slot == null)
                return;

            var resolvedScopeSubAreaId = scopeSubAreaId > 0 ? scopeSubAreaId : slot.SubAreaId;
            slot.ScopeSubAreaId = resolvedScopeSubAreaId;
            slot.EffectiveZoneLevel = GetSubAreaLevel(resolvedScopeSubAreaId);
        }

        private BountySlotRecord GenerateUnderrepresentedSlot(int characterId, int subAreaId, int slotIndex,
            List<int> monsters, DateTime expiresAt, BountyRarity rarity,
            Dictionary<BountyObjectiveType, int> actualTypeCounts,
            HashSet<int> excludedMonsterIds, HashSet<int> excludedResourceIds,
            HashSet<int> excludedCraftIds, HashSet<int> excludedCraftJobIds,
            int excludedDungeonId,
            HashSet<int> excludedResourceJobIds = null,
            int scopeSubAreaId = 0)
        {
            var preferredTypes = new[]
            {
                BountyObjectiveType.DefeatMonsters,
                BountyObjectiveType.CraftItems,
                BountyObjectiveType.DefeatDungeon
            };

            foreach (var type in preferredTypes.Where(type => GetTypeCount(actualTypeCounts, type) < GetMaxContractsPerBoard(type)))
            {
                var slot = GenerateSlotByType(type, characterId, subAreaId, slotIndex, monsters, rarity, expiresAt,
                    excludedMonsterIds, excludedResourceIds, excludedResourceJobIds,
                    excludedCraftIds, excludedCraftJobIds, excludedDungeonId, scopeSubAreaId);
                if (slot != null)
                    return slot;
            }

            return null;
        }

        private static void ApplyContractKind(BountySlotRecord slot, BountyReputationProgress progress, int slotIndex)
        {
            if (slot == null)
                return;

            var kind = BountyReputationService.GetContractKindForSlot(progress, slotIndex, slot.Rarity);
            slot.ContractKind = kind;
            slot.DisplayName = BountyReputationService.DecorateContractDisplayName(slot.DisplayName, kind);
        }

        private static int GetTypeCount(Dictionary<BountyObjectiveType, int> typeCounts, BountyObjectiveType type)
        {
            if (typeCounts == null)
                return 0;

            typeCounts.TryGetValue(type, out var count);
            return count;
        }

        internal static int GetMaxContractsPerBoard(BountyObjectiveType type)
        {
            if (type == BountyObjectiveType.DefeatDungeon || IsWarBountyObjective(type))
                return 1;
            return 2;
        }

        internal static int GetMaxContractsPerBoard(BountyObjectiveType type, BountyBoardMode mode)
        {
            if (mode == BountyBoardMode.Mixed)
                return GetMaxContractsPerBoard(type);

            if (IsWarBountyObjective(type) && mode == BountyBoardMode.PvP)
                return CONTRACTS_PER_CATEGORY_BOARD;

            if (type == BountyObjectiveType.DefeatDungeon || IsWarBountyObjective(type))
                return 1;

            return CONTRACTS_PER_CATEGORY_BOARD;
        }

        internal static int GetBoardSlotCountForMode(int reputationRank, BountyBoardMode? boardMode)
        {
            if (!boardMode.HasValue)
                return BountyReputationService.GetBoardSlotCount(reputationRank);

            return CONTRACTS_PER_CATEGORY_BOARD;
        }

        private static BountyObjectiveType? GetFillObjectiveTypeForBoardMode(BountyBoardMode? boardMode)
        {
            if (!boardMode.HasValue || boardMode.Value == BountyBoardMode.Mixed)
                return null;

            switch (boardMode.Value)
            {
                case BountyBoardMode.Hunting:
                    return BountyObjectiveType.DefeatMonsters;
                case BountyBoardMode.Gathering:
                    return null;
                case BountyBoardMode.Crafting:
                    return BountyObjectiveType.CraftItems;
                case BountyBoardMode.PvP:
                    return null;
                default:
                    return null;
            }
        }

        internal static bool IsWarBountyObjective(BountyObjectiveType objectiveType)
        {
            return objectiveType == BountyObjectiveType.PvpHunt ||
                   objectiveType == BountyObjectiveType.PvpKolizeum1v1 ||
                   objectiveType == BountyObjectiveType.PvpKolizeum3v3;
        }

        internal static bool IsKolizeumBountyObjective(BountyObjectiveType objectiveType)
        {
            return objectiveType == BountyObjectiveType.PvpKolizeum1v1 ||
                   objectiveType == BountyObjectiveType.PvpKolizeum3v3;
        }

        internal static int GetKolizeumModeForObjective(BountyObjectiveType objectiveType)
        {
            if (objectiveType == BountyObjectiveType.PvpKolizeum1v1)
                return KOLIZEUM_1V1_MODE;
            if (objectiveType == BountyObjectiveType.PvpKolizeum3v3)
                return KOLIZEUM_3V3_MODE;
            return 0;
        }

        private static int NormalizeKolizeumMode(int arenaMode)
        {
            return arenaMode == KOLIZEUM_1V1_MODE ? KOLIZEUM_1V1_MODE : KOLIZEUM_3V3_MODE;
        }

        private static BountyObjectiveType GetKolizeumObjectiveTypeForMode(int arenaMode)
        {
            return NormalizeKolizeumMode(arenaMode) == KOLIZEUM_1V1_MODE
                ? BountyObjectiveType.PvpKolizeum1v1
                : BountyObjectiveType.PvpKolizeum3v3;
        }

        private static BountyObjectiveType RollWarBountyObjectiveType()
        {
            var types = GetWarBountyObjectiveTypes();
            return types[Rng.Next(types.Length)];
        }

        private static BountyObjectiveType[] GetWarBountyObjectiveTypes()
        {
            return new[]
            {
                BountyObjectiveType.PvpHunt,
                BountyObjectiveType.PvpKolizeum1v1,
                BountyObjectiveType.PvpKolizeum3v3
            };
        }

        private static void RegisterActualType(Dictionary<BountyObjectiveType, int> typeCounts, BountyObjectiveType type)
        {
            if (typeCounts == null)
                return;

            typeCounts.TryGetValue(type, out var count);
            typeCounts[type] = count + 1;
        }

        private BountySlotRecord GenerateSlotByType(BountyObjectiveType objectiveType, int characterId, int subAreaId,
            int slotIndex, List<int> monsters, BountyRarity rarity, DateTime expiresAt,
            HashSet<int> excludedMonsterIds = null,
            HashSet<int> excludedResourceIds = null,
            HashSet<int> excludedResourceJobIds = null,
            HashSet<int> excludedCraftIds = null,
            HashSet<int> excludedCraftJobIds = null,
            int excludedDungeonId = 0,
            int scopeSubAreaId = 0)
        {
            switch (objectiveType)
            {
                case BountyObjectiveType.HarvestItems:
                    return null;
                case BountyObjectiveType.CraftItems:
                    return GenerateCraftingSlot(characterId, subAreaId, slotIndex, rarity, expiresAt,
                        excludedCraftIds, excludedCraftJobIds, scopeSubAreaId);
                case BountyObjectiveType.DefeatDungeon:
                    return GenerateDungeonSlot(characterId, subAreaId, slotIndex, expiresAt, excludedDungeonId, scopeSubAreaId);
                case BountyObjectiveType.PvpHunt:
                    return GeneratePvpHuntSlot(characterId, subAreaId, slotIndex, rarity, expiresAt, scopeSubAreaId);
                case BountyObjectiveType.PvpKolizeum1v1:
                    return GenerateKolizeumSlot(characterId, subAreaId, slotIndex, rarity, expiresAt, KOLIZEUM_1V1_MODE);
                case BountyObjectiveType.PvpKolizeum3v3:
                    return GenerateKolizeumSlot(characterId, subAreaId, slotIndex, rarity, expiresAt, KOLIZEUM_3V3_MODE);
                default:
                    return GenerateMonsterSlot(characterId, subAreaId, slotIndex, monsters, rarity, expiresAt,
                        excludedMonsterIds, scopeSubAreaId);
            }
        }

        private BountySlotRecord GenerateMonsterSlot(int characterId, int subAreaId, int slotIndex, List<int> monsters,
            BountyRarity rarity, DateTime expiresAt,
            HashSet<int> excludedMonsterIds = null,
            int scopeSubAreaId = 0)
        {
            if (monsters == null || monsters.Count == 0)
                return null;

            // Filter out excluded monsters from the candidate pool
            var candidateMonsters = excludedMonsterIds != null && excludedMonsterIds.Count > 0
                ? monsters.Where(m => !excludedMonsterIds.Contains(m)).ToList()
                : monsters;

            var targetCount = BountySlotRecord.GetTargetCountForRarity(rarity);
            if (candidateMonsters.Count < targetCount)
                candidateMonsters = monsters;

            var (minKills, maxKills) = BountySlotRecord.GetKillRangeForRarity(rarity);
            var selectedSubAreaIds = SelectMonsterBountySubAreas(subAreaId, rarity, targetCount, scopeSubAreaId);
            var familyPool = SelectMonsterFamilyPool(candidateMonsters, ResolveMonsterFamilyId, targetCount, Rng);
            var targets = GenerateTargets(familyPool, targetCount, minKills, maxKills);

            if (targets.Count == 0)
                targets = GenerateTargets(candidateMonsters, targetCount, minKills, maxKills);

            if (targets.Count == 0)
                return null;

            var displayName = GenerateMultiTargetContractName(rarity, selectedSubAreaIds);

            return new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = displayName,
                Targets = targets
            };
        }

        private BountySlotRecord GenerateGatheringSlot(int characterId, int subAreaId, int slotIndex, BountyRarity rarity,
            DateTime expiresAt,
            HashSet<int> excludedResourceIds = null,
            HashSet<int> excludedResourceJobIds = null)
        {
            var character = World.Instance.GetCharacter(characterId);
            var harvestTargets = character != null
                ? GetHarvestableTargetsForCharacter(character, subAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId);
            var targetIds = SelectGatheringTargetIds(harvestTargets, GetGatheringTargetCountForRarity(rarity),
                excludedResourceIds, excludedResourceJobIds, Rng);

            if (targetIds.Count == 0)
                return null;

            var displayName = GenerateGatheringContractName(subAreaId, rarity);
            var targetsByItemId = harvestTargets
                .GroupBy(target => target.ItemId)
                .ToDictionary(group => group.Key, group => group.First());
            var targets = targetIds
                .Select(targetId => new BountyTarget(targetId,
                    RollGatheringCount(rarity, character, GetHarvestableTarget(targetsByItemId, targetId), targetIds.Count)))
                .ToList();

            return new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.HarvestItems,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = displayName,
                Targets = targets
            };
        }

        internal static bool IsZoneMilestoneCompletionCount(int completedCount)
        {
            return completedCount > 0 && completedCount % ZONE_MILESTONE_INTERVAL == 0;
        }

        internal static bool IsHarvestMilestoneCompletionCount(int completedCount)
        {
            return completedCount > 0 && completedCount % HARVEST_MILESTONE_INTERVAL == 0;
        }

        internal static bool IsCraftMilestoneCompletionCount(int completedCount)
        {
            return completedCount > 0 && completedCount % CRAFT_MILESTONE_INTERVAL == 0;
        }

        internal static bool CanOfferZoneMilestoneForBoard(BountySlotRecord completedContract)
        {
            return completedContract != null && completedContract.BoardMode == BountyBoardMode.Hunting;
        }

        private List<BountyZoneItemsResolver.HarvestableItemTarget> GetHarvestableTargetsForCharacter(Character character, int subAreaId)
        {
            var targets = BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId);
            return targets.Where(target => CanCharacterHarvestTarget(character, target)).ToList();
        }

        private bool HasHarvestableItemsForCharacter(Character character, int subAreaId)
        {
            return GetHarvestableTargetsForCharacter(character, subAreaId).Count > 0;
        }

        internal static int SelectGatheringTargetId(
            IEnumerable<BountyZoneItemsResolver.HarvestableItemTarget> targets,
            ISet<int> excludedResourceIds = null,
            Random rng = null)
        {
            var selected = SelectGatheringTargetIds(targets, 1, excludedResourceIds, null, rng);
            return selected.Count > 0 ? selected[0] : 0;
        }

        internal static List<int> SelectGatheringTargetIds(
            IEnumerable<BountyZoneItemsResolver.HarvestableItemTarget> targets,
            int targetCount,
            ISet<int> excludedResourceIds = null,
            ISet<int> excludedJobIds = null,
            Random rng = null)
        {
            if (targets == null)
                return new List<int>();

            var eligible = targets
                .Where(target => target.ItemId > 0 && target.JobId > 0)
                .GroupBy(target => new { target.ItemId, target.JobId })
                .Select(group => group.First())
                .ToList();
            if (eligible.Count == 0)
                return new List<int>();

            var pool = excludedResourceIds != null && excludedResourceIds.Count > 0
                ? eligible.Where(target => !excludedResourceIds.Contains(target.ItemId)).ToList()
                : eligible;
            if (pool.Count == 0)
                pool = eligible;

            if (excludedJobIds != null && excludedJobIds.Count > 0)
            {
                var jobBalancedPool = pool
                    .Where(target => !excludedJobIds.Contains(target.JobId))
                    .ToList();
                if (jobBalancedPool.Count > 0)
                    pool = jobBalancedPool;
            }

            var random = rng ?? Rng;
            var jobGroups = pool
                .GroupBy(target => target.JobId)
                .Select(group => group.Select(target => target.ItemId).Distinct().ToList())
                .Where(group => group.Count > 0)
                .ToList();
            if (jobGroups.Count == 0)
                return new List<int>();

            var desiredCount = Math.Max(1, Math.Min(targetCount, pool.Select(target => target.ItemId).Distinct().Count()));
            var selected = new List<int>();
            var usedItems = new HashSet<int>();

            while (jobGroups.Count > 0 && selected.Count < desiredCount)
            {
                var jobIndex = random.Next(jobGroups.Count);
                var selectedJobItems = jobGroups[jobIndex];
                jobGroups.RemoveAt(jobIndex);

                var availableItems = selectedJobItems.Where(candidateItemId => !usedItems.Contains(candidateItemId)).ToList();
                if (availableItems.Count == 0)
                    continue;

                var selectedItemId = availableItems[random.Next(availableItems.Count)];
                selected.Add(selectedItemId);
                usedItems.Add(selectedItemId);
            }

            if (selected.Count < desiredCount)
            {
                var remainingItems = pool
                    .Select(target => target.ItemId)
                    .Distinct()
                    .Where(itemId => !usedItems.Contains(itemId))
                    .OrderBy(_ => random.Next())
                    .ToList();

                foreach (var itemId in remainingItems)
                {
                    selected.Add(itemId);
                    if (selected.Count >= desiredCount)
                        break;
                }
            }

            return selected;
        }

        private static bool CanCharacterHarvestTarget(Character character, BountyZoneItemsResolver.HarvestableItemTarget target)
        {
            if (character?.Jobs == null || target.JobId <= 0)
                return false;

            if (target.JobId == (int)JobEnum.BASE)
                return true;

            var job = character.Jobs.FirstOrDefault(entry => entry.Id == target.JobId);
            return job != null && job.Level >= target.LevelMin;
        }

        private static bool CanCharacterHarvestItem(Character character, int subAreaId, int itemId)
        {
            if (itemId <= 0)
                return false;

            return BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId)
                .Where(target => target.ItemId == itemId)
                .Any(target => CanCharacterHarvestTarget(character, target));
        }

        private BountySlotRecord GenerateCraftingSlot(int characterId, int subAreaId, int slotIndex, BountyRarity rarity,
            DateTime expiresAt,
            HashSet<int> excludedCraftIds = null,
            HashSet<int> excludedCraftJobIds = null,
            int scopeSubAreaId = 0)
        {
            var character = World.Instance.GetCharacter(characterId);
            var zoneLevel = ResolveBountyZoneLevel(subAreaId, scopeSubAreaId);

            rarity = EnsureCraftMinimumRarity(rarity);
            var items = character != null
                ? GetCraftableItemsForCharacter(character, subAreaId, scopeSubAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId);

            // Filter out excluded craft items
            if (excludedCraftIds != null && excludedCraftIds.Count > 0)
            {
                var filteredItems = items.Where(i => !excludedCraftIds.Contains(i)).ToList();
                if (filteredItems.Count > 0)
                    items = filteredItems;
            }

            if (items.Count == 0)
                return null;

            var candidates = character != null
                ? BuildCraftTargetCandidates(character, items)
                : BuildBountyCraftTargetCandidates(items, zoneLevel);
            var targetId = SelectBestCraftTargetId(candidates, zoneLevel,
                excludedCraftIds, excludedCraftJobIds, Rng);
            if (targetId <= 0)
                return null;

            var targetCount = character != null ? CraftSupplyCatalog.Quantity(character, targetId, RollCraftingCount(rarity)) : 1;
            var displayName = GenerateCraftingContractName(subAreaId, rarity);

            return new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.CraftItems,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = displayName,
                Targets = new List<BountyTarget> { new BountyTarget(targetId, targetCount) }
            };
        }

        private static BountyRarity EnsureCraftMinimumRarity(BountyRarity rarity)
        {
            return rarity < BountyRarity.Rare ? BountyRarity.Rare : rarity;
        }

        private BountySlotRecord GenerateDungeonSlot(int characterId, int subAreaId, int slotIndex,
            DateTime expiresAt, int excludedDungeonId = 0, int scopeSubAreaId = 0)
        {
            var dungeon = GetDungeonForSubArea(subAreaId, scopeSubAreaId);

            // Try alternate dungeon if the best one is excluded
            if (excludedDungeonId != 0 && dungeon?.Id == excludedDungeonId)
            {
                var alternates = GetDungeonsForBountyZone(subAreaId, scopeSubAreaId)
                    .Where(d => d.Id != excludedDungeonId)
                    .ToList();
                if (alternates != null && alternates.Count > 0)
                    dungeon = alternates[Rng.Next(alternates.Count)];
            }

            if (dungeon == null)
                return null;

            var displayName = BuildContractTitle(BountyObjectiveType.DefeatDungeon, BountyRarity.Legendary,
                GetBountyZoneScopeLabel(subAreaId));

            return new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.DefeatDungeon,
                Rarity = BountyRarity.Legendary,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Legendary),
                DisplayName = displayName,
                Targets = new List<BountyTarget> { new BountyTarget(dungeon.Id, 1) }
            };
        }

        private static readonly string[] PvpTargetNames = new[]
        {
            "Lordvoldemort", "DarkSoull", "Voldy", "ShadowHunter", "BloodReaper",
            "SkullBreaker", "NightStalker", "DoomBringer", "IronWraith", "RoguePhantom"
        };

        private BountySlotRecord GeneratePvpHuntSlot(int characterId, int subAreaId, int slotIndex,
            BountyRarity rarity, DateTime expiresAt, int scopeSubAreaId = 0)
        {
            if (rarity < BountyRarity.Rare)
                rarity = BountyRarity.Rare;

            var zoneLevel = ResolveBountyZoneLevel(subAreaId, scopeSubAreaId);
            var eligibleMaps = GetPvpEligibleMaps(subAreaId, scopeSubAreaId);
            if (eligibleMaps == null || eligibleMaps.Count == 0)
                return null;

            var targetMap = eligibleMaps[Rng.Next(eligibleMaps.Count)];
            var walkableCells = targetMap.Cells
                .Where(c => c != null && c.Walkable && !c.NonWalkableDuringFight)
                .ToList();
            if (walkableCells.Count == 0)
                return null;
            var targetCell = walkableCells[Rng.Next(walkableCells.Count)];

            var availableBreeds = Breeds.BreedManager.AvailableBreeds
                .Where(b => Breeds.BreedManager.Instance?.GetBreed(b) != null)
                .ToList();
            if (availableBreeds.Count == 0)
                return null;
            var targetBreed = (int)availableBreeds[Rng.Next(availableBreeds.Count)];

            var alignmentSide = Rng.Next(2) == 0
                ? (int)DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_ANGEL
                : (int)DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_EVIL;

            var character = World.Instance.GetCharacter(characterId);
            var playerLevel = character?.Level ?? 0;
            var targetLevel = zoneLevel;
            if (playerLevel > 0)
            {
                switch (rarity)
                {
                    case BountyRarity.Common:
                        targetLevel = Math.Max(1, playerLevel - 5);
                        break;
                    case BountyRarity.Rare:
                        targetLevel = Math.Max(1, playerLevel - 2);
                        break;
                    case BountyRarity.Epic:
                        targetLevel = playerLevel;
                        break;
                    case BountyRarity.Legendary:
                        targetLevel = Math.Min(playerLevel, playerLevel);
                        break;
                }
            }

            var targetName = PvpTargetNames[Rng.Next(PvpTargetNames.Length)];

            var displayName = BuildContractTitle(BountyObjectiveType.PvpHunt, rarity,
                GetBountyZoneScopeLabel(subAreaId));

            var slot = new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)BountyObjectiveType.PvpHunt,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = displayName,
                Targets = new List<BountyTarget> { new BountyTarget(targetBreed, targetLevel) },
                PendingPvpTarget = new BountyPvpTargetRecord
                {
                    TargetMapId = targetMap.Id,
                    TargetCellId = targetCell.Id,
                    TargetBreed = targetBreed,
                    TargetLevel = targetLevel,
                    TargetName = targetName,
                    TargetAlignmentSide = alignmentSide
                }
            };

            return slot;
        }

        private BountySlotRecord GenerateKolizeumSlot(int characterId, int subAreaId, int slotIndex,
            BountyRarity rarity, DateTime expiresAt, int kolizeumMode)
        {
            if (rarity < BountyRarity.Rare)
                rarity = BountyRarity.Rare;

            var objectiveType = GetKolizeumObjectiveTypeForMode(kolizeumMode);
            return new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = subAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)objectiveType,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = BuildContractTitle(objectiveType, rarity, GetBountyZoneScopeLabel(subAreaId)),
                Targets = new List<BountyTarget> { new BountyTarget(kolizeumMode, 1) }
            };
        }

        private List<Maps.Map> GetPvpEligibleMaps(int subAreaId, int scopeSubAreaId = 0)
        {
            var maps = new List<Maps.Map>();
            var fallbackMaps = new List<Maps.Map>();
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea?.Area?.SubAreas == null)
                return maps;

            var targetSubAreaIds = scopeSubAreaId > 0
                ? GetBountyZoneSubAreaIdsAtOrBelowScopeLevel(subAreaId, scopeSubAreaId)
                : GetBountyZoneSubAreaIds(subAreaId);

            foreach (var id in targetSubAreaIds)
            {
                var sa = World.Instance.GetSubArea(id);
                if (sa == null) continue;
                foreach (var map in sa.Maps)
                {
                    if (map.Outdoor &&
                        map.AllowAggression &&
                        !_dungeonMapIds.Contains(map.Id) &&
                        !map.Record.SpawnDisabled)
                    {
                        maps.Add(map);
                    }
                    else if (map.Outdoor &&
                             !_dungeonMapIds.Contains(map.Id) &&
                             !map.Record.SpawnDisabled)
                    {
                        fallbackMaps.Add(map);
                    }
                }
            }

            if (maps.Count == 0 && fallbackMaps.Count > 0)
            {
                Logger.Debug("[BountySlotManager] No AllowAggression maps found in SubArea {0} (scope={1}), falling back to outdoor maps without aggression flag ({2} maps available)",
                    subAreaId, scopeSubAreaId, fallbackMaps.Count);
                return fallbackMaps;
            }

            return maps;
        }

        private bool PersistPendingPvpTarget(BountySlotRecord slot)
        {
            var record = slot?.PendingPvpTarget;
            if (record == null || slot.Id <= 0)
                return false;

            record.BountySlotId = slot.Id;

            try
            {
                ExecuteDb(() =>
                {
                    using (var transaction = Database.GetTransaction())
                    {
                        Database.Execute(
                            "DELETE FROM bounty_pvp_targets WHERE BountySlotId = @0",
                            slot.Id);
                        Database.Insert(record);
                        transaction.Complete();
                    }
                });
                slot.PendingPvpTarget = null;
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountySlotManager] Failed to persist PVP target record for slot {0}", slot.Id);
                return false;
            }
        }

        private BountySlotRecord GenerateZoneMilestoneSlot(int characterId, int subAreaId, int slotIndex, DateTime expiresAt)
        {
            var character = World.Instance.GetCharacter(characterId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
            if (HasDungeonInZone(subAreaId, scopeSubAreaId))
            {
                var dungeonSlot = GenerateDungeonSlot(characterId, subAreaId, slotIndex, expiresAt, scopeSubAreaId: scopeSubAreaId);
                ApplyRewardScope(dungeonSlot, scopeSubAreaId);
                return dungeonSlot;
            }

            var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
            var selectedType = RollObjectiveType(BountyRarity.Legendary, hasDungeon: false);

            return CreateSlotForObjective(selectedType, characterId, subAreaId, slotIndex,
                monsters, BountyRarity.Legendary, expiresAt, scopeSubAreaId: scopeSubAreaId);
        }

        /// <summary>
        /// Generate multiple distinct monster targets for a bounty
        /// </summary>
        private List<BountyTarget> GenerateTargets(List<int> availableMonsters, int targetCount, int minKills, int maxKills)
        {
            var targets = new List<BountyTarget>();
            var usedMonsters = new HashSet<int>();

            // Clamp targetCount to available monsters
            var actualTargetCount = Math.Min(targetCount, availableMonsters.Count);

            for (int i = 0; i < actualTargetCount; i++)
            {
                // Pick a random monster not already used
                int monsterId;
                int attempts = 0;
                do
                {
                    monsterId = availableMonsters[Rng.Next(availableMonsters.Count)];
                    attempts++;
                } while (usedMonsters.Contains(monsterId) && attempts < 50);

                // If we couldn't find a unique monster after 50 attempts, allow duplicates
                usedMonsters.Add(monsterId);

                var killCount = Rng.Next(minKills, maxKills + 1);
                targets.Add(new BountyTarget(monsterId, killCount));
            }

            return targets;
        }

        /// <summary>
        /// Generate display name for multi-target contract
        /// </summary>
        private string GenerateMultiTargetContractName(BountyRarity rarity, IEnumerable<int> subAreaIds = null)
        {
            return BuildContractTitle(BountyObjectiveType.DefeatMonsters, rarity, GetContractScopeLabel(subAreaIds));
        }

        private string GenerateGatheringContractName(int subAreaId, BountyRarity rarity)
        {
            return BuildContractTitle(BountyObjectiveType.HarvestItems, rarity, GetBountyZoneScopeLabel(subAreaId));
        }

        private string GenerateCraftingContractName(int subAreaId, BountyRarity rarity)
        {
            return BuildContractTitle(BountyObjectiveType.CraftItems, rarity, GetBountyZoneScopeLabel(subAreaId));
        }

        /// <summary>
        /// Generate a display name for a legacy single-target contract (backward compat)
        /// </summary>
        private string GenerateContractName(MonsterTemplate monster, int count, BountyRarity rarity)
        {
            return BuildContractTitle(BountyObjectiveType.DefeatMonsters, rarity, string.Empty);
        }

        internal static string BuildContractTitle(BountyObjectiveType objectiveType, BountyRarity rarity, string scopeLabel = null)
        {
            var title = GetContractTitle(objectiveType);
            var normalizedScope = string.IsNullOrWhiteSpace(scopeLabel) ? string.Empty : scopeLabel.Trim();
            var scope = string.IsNullOrWhiteSpace(normalizedScope) ? string.Empty : $" {normalizedScope}";
            return $"{GetRarityPrefix(rarity)}{title}{scope}";
        }

        private static string GetContractTitle(BountyObjectiveType objectiveType)
        {
            switch (objectiveType)
            {
                case BountyObjectiveType.HarvestItems:
                    return "Réquisition de ressources";
                case BountyObjectiveType.CraftItems:
                    return "Commande d'atelier";
                case BountyObjectiveType.DefeatDungeon:
                    return "Mandat de donjon";
                case BountyObjectiveType.PvpHunt:
                    return "Prime de guerre";
                case BountyObjectiveType.PvpKolizeum1v1:
                    return "Prime de guerre - Kolizeum 1v1";
                case BountyObjectiveType.PvpKolizeum3v3:
                    return "Prime de guerre - Kolizeum 3v3";
                default:
                    return "Prime de chasse";
            }
        }

        internal static string GetRarityPrefix(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary: return "[Légendaire] ";
                case BountyRarity.Epic: return "[Épique] ";
                case BountyRarity.Rare: return "[Rare] ";
                case BountyRarity.Common: return string.Empty;
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Returns visible, level-appropriate craft item IDs that the character
        /// can actually craft given their job levels.
        /// </summary>
        private List<int> GetCraftableItemsForCharacter(Character character, int subAreaId, int scopeSubAreaId = 0)
        {
            return BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId)
                .Where(itemId => CanCharacterCraftItem(character, itemId))
                .Distinct()
                .ToList();
        }

        private static int CountCraftJobs(IEnumerable<int> itemIds)
        {
            if (itemIds == null)
                return 0;

            return itemIds
                .Select(ResolveCraftJobId)
                .Where(jobId => jobId > 0)
                .Distinct()
                .Count();
        }

        internal static int SelectBestCraftTargetId(IEnumerable<CraftTargetCandidate> candidates, int zoneLevel,
            ISet<int> excludedItemIds = null, ISet<int> excludedJobIds = null, Random rng = null)
        {
            var selected = SelectBestCraftTarget(candidates, zoneLevel, excludedItemIds, excludedJobIds, rng);
            return selected.ItemId;
        }

        internal static List<CraftTargetCandidate> SelectCycleCraftTargets(
            IEnumerable<CraftTargetCandidate> candidates, int zoneLevel, int targetCount,
            bool preferComplex, Func<CraftTargetCandidate, double> complexitySelector)
        {
            if (candidates == null || targetCount <= 0 || complexitySelector == null)
                return new List<CraftTargetCandidate>();

            var zoneCandidates = GetCraftTargetsInZoneLevelBand(candidates, zoneLevel, targetCount);
            var ordered = preferComplex
                ? zoneCandidates.OrderByDescending(complexitySelector)
                : zoneCandidates.OrderBy(complexitySelector);

            return ordered.Take(targetCount).ToList();
        }

        internal static CraftTargetCandidate SelectBestCraftTarget(IEnumerable<CraftTargetCandidate> candidates,
            int zoneLevel, ISet<int> excludedItemIds = null, ISet<int> excludedJobIds = null, Random rng = null,
            bool balanceJobs = true)
        {
            if (candidates == null)
                return default(CraftTargetCandidate);

            var normalizedZoneLevel = Math.Max(1, zoneLevel);
            var eligible = FilterCraftCandidatesForZone(candidates, normalizedZoneLevel, 1);
            if (eligible.Count == 0)
                return default(CraftTargetCandidate);

            var pool = excludedItemIds != null && excludedItemIds.Count > 0
                ? eligible.Where(candidate => !excludedItemIds.Contains(candidate.ItemId)).ToList()
                : eligible;
            if (pool.Count == 0)
                pool = eligible;

            var zoneLevelPool = pool
                .Where(candidate => IsInCraftZoneLevelBand(candidate, normalizedZoneLevel))
                .ToList();
            var usesZoneLevelFallback = zoneLevelPool.Count == 0;
            if (!usesZoneLevelFallback)
                pool = zoneLevelPool;

            if (excludedJobIds != null && excludedJobIds.Count > 0)
            {
                var jobBalancedPool = pool
                    .Where(candidate => candidate.JobId <= 0 || !excludedJobIds.Contains(candidate.JobId))
                    .ToList();
                if (jobBalancedPool.Count > 0)
                    pool = jobBalancedPool;
                else if (pool.All(candidate => candidate.JobId > 0 && excludedJobIds.Contains(candidate.JobId)))
                    return default(CraftTargetCandidate);
            }

            var random = rng ?? Rng;
            if (balanceJobs)
            {
                var jobGroups = pool
                    .GroupBy(candidate => candidate.JobId)
                    .Where(group => group.Any())
                    .ToList();
                if (jobGroups.Count > 1)
                    pool = jobGroups[random.Next(jobGroups.Count)].ToList();
            }

            var bestScore = pool.Min(candidate => GetCraftTargetScore(candidate, normalizedZoneLevel));
            var bestLevel = pool
                .Where(candidate => GetCraftTargetScore(candidate, normalizedZoneLevel) == bestScore)
                .Max(candidate => candidate.ResultLevel);

            var best = pool
                .Where(candidate => GetCraftTargetScore(candidate, normalizedZoneLevel) == bestScore &&
                                    candidate.ResultLevel == bestLevel)
                .ToList();

            return best.Count == 1
                ? best[0]
                : best[random.Next(best.Count)];
        }

        /// <summary>
        /// Filters craft targets with a result level that belongs to the zone
        /// and ingredients that are reachable from the same level range.
        /// If the strict pool is empty (or too small for a multi-target offer),
        /// a wider ingredient cap keeps the board from becoming empty.
        /// </summary>
        internal static List<CraftTargetCandidate> FilterCraftCandidatesForZone(
            IEnumerable<CraftTargetCandidate> candidates, int zoneLevel, int minimumCount = 1)
        {
            if (candidates == null)
                return new List<CraftTargetCandidate>();

            var normalizedZoneLevel = Math.Max(1, zoneLevel);
            var requiredCount = Math.Max(1, minimumCount);
            var resultEnvelope = candidates
                .Where(IsEligibleCraftTarget)
                .Where(candidate => IsCraftTargetInResultEnvelope(candidate, normalizedZoneLevel))
                .ToList();
            if (resultEnvelope.Count == 0)
                return resultEnvelope;

            var strict = resultEnvelope
                .Where(candidate => IsCraftTargetWithinZoneDifficulty(candidate, normalizedZoneLevel, relaxed: false))
                .ToList();
            if (strict.Count >= requiredCount || (requiredCount == 1 && strict.Count > 0))
                return strict;

            var relaxed = resultEnvelope
                .Where(candidate => IsCraftTargetWithinZoneDifficulty(candidate, normalizedZoneLevel, relaxed: true))
                .ToList();
            if (relaxed.Count >= requiredCount)
                return relaxed;

            return strict.Count > 0 ? strict : relaxed;
        }

        internal static int GetCraftResultLevelLimit(int zoneLevel)
        {
            return Math.Min(200, Math.Max(1, zoneLevel) + CRAFT_RESULT_LEVEL_MARGIN);
        }

        internal static int GetCraftIngredientLevelLimit(int zoneLevel, bool relaxed = false)
        {
            var margin = relaxed ? CRAFT_RELAXED_INGREDIENT_LEVEL_MARGIN : CRAFT_INGREDIENT_LEVEL_MARGIN;
            return Math.Min(200, Math.Max(1, zoneLevel) + margin);
        }

        internal static bool IsCraftTargetInResultEnvelope(CraftTargetCandidate candidate, int zoneLevel)
        {
            return candidate.ResultLevel >= MIN_CRAFT_BOUNTY_RESULT_LEVEL &&
                   candidate.ResultLevel <= GetCraftResultLevelLimit(zoneLevel);
        }

        internal static bool IsCraftTargetWithinZoneDifficulty(CraftTargetCandidate candidate,
            int zoneLevel, bool relaxed = false)
        {
            return candidate.MaxIngredientLevel <= 0 ||
                   candidate.MaxIngredientLevel <= GetCraftIngredientLevelLimit(zoneLevel, relaxed);
        }

        private static bool IsEligibleCraftTarget(CraftTargetCandidate candidate)
        {
            return candidate.ItemId > 0 &&
                   candidate.ResultLevel > 0 &&
                   candidate.JobLevel > 0 &&
                   candidate.ResultLevel <= candidate.JobLevel;
        }

        private static List<CraftTargetCandidate> GetCraftTargetsInZoneLevelBand(
            IEnumerable<CraftTargetCandidate> candidates, int zoneLevel, int minimumCount = 1)
        {
            var normalizedZoneLevel = Math.Max(1, zoneLevel);
            var accessible = FilterCraftCandidatesForZone(candidates, normalizedZoneLevel, minimumCount);
            var zoneCandidates = accessible
                .Where(candidate => candidate.JobId > 0 &&
                                    IsInCraftZoneLevelBand(candidate, normalizedZoneLevel))
                .ToList();

            return zoneCandidates.Count > 0
                ? zoneCandidates
                : accessible.Where(candidate => candidate.JobId > 0).ToList();
        }

        private static bool IsInCraftZoneLevelBand(CraftTargetCandidate candidate, int zoneLevel)
        {
            var targetLevel = GetCraftTargetLevel(candidate, zoneLevel);
            var tolerance = GetCraftLevelTolerance(targetLevel);
            return candidate.ResultLevel >= Math.Max(1, targetLevel - tolerance) &&
                   candidate.ResultLevel <= targetLevel + tolerance;
        }

        private static bool IsNearCharacterCraftJobLevel(CraftTargetCandidate candidate)
        {
            var tolerance = GetCraftLevelTolerance(candidate.JobLevel);
            return candidate.ResultLevel >= Math.Max(1, candidate.JobLevel - tolerance);
        }

        private static int GetCraftLevelTolerance(int level)
        {
            return Math.Max(1, (int)Math.Ceiling(Math.Max(1, level) * CRAFT_TARGET_BAND_RATIO));
        }

        private static int GetCraftTargetScore(CraftTargetCandidate candidate, int zoneLevel)
        {
            var targetLevel = GetCraftTargetLevel(candidate, zoneLevel);
            return Math.Abs(candidate.ResultLevel - targetLevel);
        }

        private static int GetCraftTargetLevel(CraftTargetCandidate candidate, int zoneLevel)
        {
            return Math.Min(candidate.JobLevel, Math.Max(1, zoneLevel));
        }

        private static int GetCraftMinimumResultLevel(int zoneLevel)
        {
            return Math.Max(MIN_CRAFT_BOUNTY_RESULT_LEVEL,
                (int)Math.Floor(Math.Max(1, zoneLevel) * CRAFT_ZONE_MIN_LEVEL_RATIO));
        }

        private static int GetCraftPreferredMinLevel(CraftTargetCandidate candidate, int zoneLevel)
        {
            var targetLevel = GetCraftTargetLevel(candidate, zoneLevel);
            var tolerance = GetCraftLevelTolerance(targetLevel);
            return Math.Max(1, targetLevel - tolerance);
        }

        private static List<CraftTargetCandidate> BuildCraftTargetCandidates(Character character, IEnumerable<int> itemIds)
        {
            if (character?.Jobs == null || itemIds == null)
                return new List<CraftTargetCandidate>();

            var candidates = new List<CraftTargetCandidate>();
            foreach (var itemId in itemIds.Distinct())
            {
                if (!TryGetCraftTargetCandidate(character, itemId, out var candidate))
                    continue;

                candidates.Add(candidate);
            }

            return candidates;
        }

        internal static List<CraftTargetCandidate> BuildBountyCraftTargetCandidates(IEnumerable<int> itemIds, int zoneLevel)
        {
            if (itemIds == null)
                return new List<CraftTargetCandidate>();

            var candidates = new List<CraftTargetCandidate>();
            var targetLevel = Math.Max(1, zoneLevel);
            foreach (var itemId in itemIds.Distinct())
            {
                if (!JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) || recipe == null)
                    continue;

                var resultLevel = (int)recipe.ResultLevel;
                if (resultLevel <= 0)
                    continue;

                candidates.Add(new CraftTargetCandidate(itemId, resultLevel,
                    Math.Max(targetLevel, resultLevel), recipe.JobId,
                    BountyZoneItemsResolver.Instance.GetCraftIngredientLevel(itemId)));
            }

            return candidates;
        }

        private static List<CraftMilestoneSetCandidate> BuildCompleteCraftMilestoneSets(
            IEnumerable<CraftTargetCandidate> candidates)
        {
            if (candidates == null)
                return new List<CraftMilestoneSetCandidate>();

            var candidatesByItemId = candidates
                .Where(candidate => candidate.ItemId > 0)
                .GroupBy(candidate => candidate.ItemId)
                .ToDictionary(group => group.Key, group => group.First());
            var itemSetIds = candidatesByItemId.Keys
                .Select(itemId => ItemManager.Instance.TryGetTemplate(itemId))
                .Where(template => template != null && template.ItemSetId > 0)
                .Select(template => template.ItemSetId)
                .Distinct()
                .ToList();
            var completeSets = new List<CraftMilestoneSetCandidate>();

            foreach (var itemSetId in itemSetIds)
            {
                var itemSet = ItemManager.Instance.TryGetItemSetTemplate((uint)itemSetId);
                var requiredItemIds = itemSet?.Items?
                    .Where(item => item != null && item.Id > 0)
                    .Select(item => (int)item.Id)
                    .Distinct()
                    .ToList();
                if (requiredItemIds == null || requiredItemIds.Count < 2 ||
                    requiredItemIds.Any(itemId => !candidatesByItemId.ContainsKey(itemId)))
                    continue;

                var targets = requiredItemIds.Select(itemId => candidatesByItemId[itemId]).ToList();
                var averageLevel = (int)Math.Round(targets.Average(target => (double)target.ResultLevel));
                completeSets.Add(new CraftMilestoneSetCandidate(itemSetId, averageLevel, targets, itemSet.Name));
            }

            return completeSets;
        }

        internal static CraftMilestoneSetCandidate SelectLegendaryCraftMilestoneSet(
            IEnumerable<CraftMilestoneSetCandidate> candidates, int zoneLevel, Random rng = null)
        {
            if (candidates == null)
                return default(CraftMilestoneSetCandidate);

            var normalizedZoneLevel = Math.Max(1, zoneLevel);
            var maximumLevelGap = Math.Max(10,
                (int)Math.Ceiling(normalizedZoneLevel * CRAFT_MILESTONE_SET_LEVEL_TOLERANCE_RATIO));
            var eligible = candidates
                .Where(candidate => candidate.ItemSetId > 0 && candidate.Targets != null && candidate.Targets.Count >= 2)
                .Where(candidate => Math.Abs(candidate.AverageLevel - normalizedZoneLevel) <= maximumLevelGap)
                .ToList();
            if (eligible.Count == 0)
                return default(CraftMilestoneSetCandidate);

            var bestGap = eligible.Min(candidate => Math.Abs(candidate.AverageLevel - normalizedZoneLevel));
            var best = eligible
                .Where(candidate => Math.Abs(candidate.AverageLevel - normalizedZoneLevel) == bestGap)
                .ToList();
            var random = rng ?? Rng;
            return best.Count == 1 ? best[0] : best[random.Next(best.Count)];
        }

        private static bool TryGetCraftTargetCandidate(Character character, int itemId, out CraftTargetCandidate candidate)
        {
            candidate = default(CraftTargetCandidate);

            if (character?.Jobs == null)
                return false;

            if (!JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) || recipe == null)
                return false;

            var jobLevel = ResolveCharacterCraftJobLevel(character, recipe);
            if (jobLevel <= 0 || jobLevel < recipe.ResultLevel)
                return false;

            candidate = new CraftTargetCandidate(itemId, (int)recipe.ResultLevel, jobLevel, recipe.JobId,
                BountyZoneItemsResolver.Instance.GetCraftIngredientLevel(itemId));
            return true;
        }

        private static int ResolveCraftJobId(int itemId)
        {
            return JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) && recipe != null
                ? recipe.JobId
                : 0;
        }

        private static IEnumerable<int> ResolveHarvestJobIds(int subAreaId, int itemId)
        {
            if (subAreaId <= 0 || itemId <= 0)
                return Enumerable.Empty<int>();

            return BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId)
                .Where(target => target.ItemId == itemId && target.JobId > 0)
                .Select(target => target.JobId)
                .Distinct()
                .ToList();
        }

        private static int ResolveCharacterCraftJobLevel(Character character, RecipeRecord recipe)
        {
            if (character?.Jobs == null || recipe == null)
                return 0;

            if (recipe.JobId == (int)JobEnum.BASE)
                return BASE_JOB_CRAFT_LEVEL;

            var job = character.Jobs.FirstOrDefault(entry => entry.Id == recipe.JobId);
            return job?.Level ?? 0;
        }

        private bool IsCraftObjectiveFarFromBestAvailable(int subAreaId, int targetId, Character character = null)
        {
            var zoneLevel = ResolveBountyZoneLevel(subAreaId);
            var candidates = character != null
                ? BuildCraftTargetCandidates(character, GetCraftableItemsForCharacter(character, subAreaId))
                : BuildBountyCraftTargetCandidates(BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId), zoneLevel);
            if (candidates.Count == 0)
                return false;

            var current = candidates.FirstOrDefault(candidate => candidate.ItemId == targetId);
            if (current.ItemId <= 0)
                return true;

            var best = SelectBestCraftTarget(candidates, zoneLevel, balanceJobs: false);
            if (best.ItemId <= 0 || best.ItemId == targetId)
                return false;

            return GetCraftTargetScore(current, zoneLevel) - GetCraftTargetScore(best, zoneLevel) >= CRAFT_REPAIR_SCORE_GAP;
        }

        private static int ResolveBountyZoneLevel(int subAreaId, int scopeSubAreaId = 0)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea == null)
                return 1;

            var areaSubAreas = subArea.Area?.SubAreas != null
                ? subArea.Area.SubAreas
                    .Select(entry => new BountySubAreaLevel(entry.Id, (int)entry.Record.Level))
                    .Where(entry => entry.SubAreaId > 0 && entry.Level > 0)
                    .ToList()
                : new List<BountySubAreaLevel>();

            if (areaSubAreas != null && areaSubAreas.Count > 0 && scopeSubAreaId > 0)
            {
                var scopedIds = new HashSet<int>(FilterSubAreaIdsAtOrBelowScopeLevel(areaSubAreas, scopeSubAreaId));
                var scopedLevels = areaSubAreas
                    .Where(entry => scopedIds.Contains(entry.SubAreaId))
                    .Select(entry => entry.Level)
                    .ToList();

                if (scopedLevels.Count > 0)
                    return Math.Max(1, (int)Math.Round(scopedLevels.Average()));
            }

            var areaLevels = areaSubAreas
                .Select(entry => entry.Level)
                .Where(level => level > 0)
                .ToList();

            if (areaLevels != null && areaLevels.Count > 0)
                return (int)Math.Round(areaLevels.Average());

            return Math.Max(1, (int)(subArea.Record?.Level ?? 1));
        }

        internal static int GetBountyZoneLevelForDiagnostics(int subAreaId)
        {
            return ResolveBountyZoneLevel(subAreaId);
        }

        private static bool CanCharacterCraftItem(Character character, int itemId)
        {
            if (character?.Jobs == null) return false;
            if (!JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) || recipe == null)
                return false;
            if (recipe.JobId == (int)JobEnum.BASE)
                return CraftSupplyCatalog.Evaluate(character, itemId).Accessible;
            var job = character.Jobs.FirstOrDefault(j => j.Id == recipe.JobId);
            if (job == null)
                return false;
            return job.Level >= recipe.ResultLevel && CraftSupplyCatalog.Evaluate(character, itemId).Accessible;
        }

        private bool HasCraftableItemsForCharacter(Character character, int subAreaId)
        {
            var zoneLevel = ResolveBountyZoneLevel(subAreaId);
            var candidates = BuildCraftTargetCandidates(
                character,
                GetCraftableItemsForCharacter(character, subAreaId));
            return SelectBestCraftTargetId(candidates, zoneLevel) > 0;
        }

        private int RollGatheringCount(BountyRarity rarity, Character character,
            BountyZoneItemsResolver.HarvestableItemTarget target, int targetCount)
        {
            var quantity = RollGatheringQuantityForRarity(rarity, Rng);
            if (character == null)
                return quantity;

            var item = ItemManager.Instance.TryGetTemplate(target.ItemId);
            if (item == null)
                return quantity;

            return LimitGatheringQuantityByPods(quantity, character.Inventory.WeightTotal, item.RealWeight, targetCount);
        }

        internal static int LimitGatheringQuantityByPods(int quantity, uint maxPods, uint itemWeight, int targetCount)
        {
            if (quantity <= 0 || maxPods == 0 || itemWeight == 0)
                return quantity;

            var safeTargetCount = Math.Max(1, targetCount);
            var contractPodsBudget = (long)maxPods * GATHERING_CONTRACT_PODS_PERCENT / 100;
            var targetPodsBudget = contractPodsBudget / safeTargetCount;
            var maxQuantityForWeight = Math.Max(1L, targetPodsBudget / itemWeight);

            return (int)Math.Min(quantity, maxQuantityForWeight);
        }

        internal static int RollGatheringQuantityForRarity(BountyRarity rarity, Random rng = null)
        {
            var random = rng ?? Rng;
            switch (rarity)
            {
                case BountyRarity.Common: return random.Next(30, 41);
                case BountyRarity.Rare: return random.Next(60, 81);
                case BountyRarity.Epic: return random.Next(90, 121);
                case BountyRarity.Legendary: return random.Next(110, 141);
                default: return random.Next(30, 41);
            }
        }

        internal static int GetGatheringTargetCountForRarity(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Epic:
                    return 2;
                case BountyRarity.Legendary:
                    return 3;
                default:
                    return 1;
            }
        }

        private static BountyZoneItemsResolver.HarvestableItemTarget GetHarvestableTarget(
            Dictionary<int, BountyZoneItemsResolver.HarvestableItemTarget> targetsByItemId,
            int itemId)
        {
            BountyZoneItemsResolver.HarvestableItemTarget target;
            return targetsByItemId != null && targetsByItemId.TryGetValue(itemId, out target)
                ? target
                : new BountyZoneItemsResolver.HarvestableItemTarget(itemId, 0, 1);
        }

        private void RerollGatheringTargetCounts(BountySlotRecord slot, BountyRarity rarity)
        {
            if (slot == null || slot.Targets.Count == 0)
                return;

            var character = World.Instance.GetCharacter(slot.CharacterId);
            var harvestTargets = character != null
                ? GetHarvestableTargetsForCharacter(character, slot.SubAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(slot.SubAreaId);
            var targetsByItemId = harvestTargets
                .GroupBy(target => target.ItemId)
                .ToDictionary(group => group.Key, group => group.First());

            foreach (var target in slot.Targets)
            {
                target.TargetCount = RollGatheringCount(rarity, character,
                    GetHarvestableTarget(targetsByItemId, target.MonsterId), slot.Targets.Count);
            }
        }

        private int RollCraftingCount(BountyRarity rarity)
        {
            return RollCraftingQuantityForRarity(rarity, Rng);
        }

        internal static int RollCraftingQuantityForRarity(BountyRarity rarity, Random rng = null)
        {
            var random = rng ?? Rng;
            switch (rarity)
            {
                case BountyRarity.Common: return random.Next(2, 5);
                case BountyRarity.Rare: return random.Next(4, 7);
                case BountyRarity.Epic: return random.Next(8, 11);
                case BountyRarity.Legendary: return random.Next(10, 13);
                default: return random.Next(2, 5);
            }
        }

        /// <summary>
        /// Regenerate slot targets (for RegenerateSlot)
        /// </summary>
        private void RegenerateSlotTargets(BountySlotRecord slot, List<int> monsters, BountyRarity rarity,
            int scopeSubAreaId = 0)
        {
            var targetCount = BountySlotRecord.GetTargetCountForRarity(rarity);
            var (minKills, maxKills) = BountySlotRecord.GetKillRangeForRarity(rarity);

            var selectedSubAreaIds = SelectMonsterBountySubAreas(slot.SubAreaId, rarity, targetCount, scopeSubAreaId);
            var familyPool = SelectMonsterFamilyPool(monsters, ResolveMonsterFamilyId, targetCount, Rng);
            var targets = GenerateTargets(familyPool, targetCount, minKills, maxKills);
            if (targets.Count == 0)
                targets = GenerateTargets(monsters, targetCount, minKills, maxKills);

            slot.Targets = targets;
            slot.DisplayName = GenerateMultiTargetContractName(rarity, selectedSubAreaIds);
        }

        /// <summary>
        /// Refresh expired slots with new contracts
        /// </summary>
        private void RefreshExpiredSlots(int characterId, int subAreaId, List<BountySlotRecord> slots)
        {
            var character = World.Instance.GetCharacter(characterId);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
            var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
            var hasHarvestables = character != null
                ? HasHarvestableItemsForCharacter(character, subAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId).Count > 0;
            var hasCraftables = character != null
                ? HasCraftableItemsForCharacter(character, subAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId).Count > 0;
            var hasDungeon = HasDungeonInZone(subAreaId, scopeSubAreaId);
            if (monsters.Count == 0 && !hasHarvestables && !hasCraftables && !hasDungeon) return;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);

            // Find slots that need refresh: expired OR completed
            var slotsToRefresh = slots.Where(s => s.IsExpired || s.Status == BountySlotStatus.Expired || s.Status == BountySlotStatus.Completed).ToList();

            foreach (var slot in slotsToRefresh)
            {
                // Regenerate the slot data in-place (UPDATE instead of INSERT)
                RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);
            }

            if (slotsToRefresh.Count > 0)
            {
                Logger.Debug("[BountySlotManager] Refreshed {0} expired/completed slots for Character {1} in SubArea {2}",
                    slotsToRefresh.Count, characterId, subAreaId);
            }
        }

        /// <summary>
        /// Regenerate a slot with new contract data (in-place update) - multi-target aware
        /// </summary>
        private void RegenerateSlot(BountySlotRecord slot, List<int> monsters, DateTime expiresAt, int scopeSubAreaId = 0)
        {
            if (slot != null && slot.Status == BountySlotStatus.Completed &&
                !slot.TreasureRewardGranted)
                return;

            // Hunting-series cards must be regenerated through the dedicated
            // chapter-aware replacement path. Generic board refreshes must
            // never mutate one card or advance the persisted series state.
            if (slot != null && slot.IsHuntingSeries)
                return;

            if (slot.IsCycleMilestone &&
                Enum.TryParse(slot.CycleRoute, true, out BountyCycleRoute cycleRoute) &&
                Enum.IsDefined(typeof(BountyCycleCheckpoint), slot.CycleCheckpoint))
            {
                var character = World.Instance.GetCharacter(slot.CharacterId);
                var recovered = character == null
                    ? null
                    : GenerateCycleMilestoneSlot(character, slot, cycleRoute,
                        (BountyCycleCheckpoint)slot.CycleCheckpoint,
                        cycleRoute == BountyCycleRoute.WarGladiator && IsKolizeumBountyObjective(slot.ObjectiveTypeEnum)
                            ? slot.ObjectiveTypeEnum
                            : (BountyObjectiveType?)null);
                if (recovered != null)
                {
                    recovered.BoardMode = slot.BoardMode;
                    ApplySlotData(slot, recovered);
                    ExecuteDb(() => Database.Update(slot));
                    PersistPendingPvpTarget(slot);
                    Logger.Info("[BountySlotManager] Recovered cycle milestone for Character {0}: route={1}, checkpoint={2}, slot={3}",
                        slot.CharacterId, cycleRoute, slot.CycleCheckpoint, slot.Id);
                }
                return;
            }

            var forcedObjectiveType = GetFillObjectiveTypeForBoardMode(slot.BoardMode);
            var regenerated = GenerateSingleSlot(slot.CharacterId, slot.SubAreaId, slot.Slot, monsters, expiresAt,
                forcedObjectiveType: forcedObjectiveType,
                reputationRank: BountyReputationService.GetRank(slot.CharacterId, GetAreaIdFromSubArea(slot.SubAreaId)),
                scopeSubAreaId: scopeSubAreaId,
                boardMode: slot.BoardMode,
                allowFallbackObjectiveTypes: !forcedObjectiveType.HasValue);
            if (regenerated == null)
                return;

            ApplyContractKind(regenerated,
                BountyReputationService.GetProgress(slot.CharacterId, GetAreaIdFromSubArea(slot.SubAreaId)),
                slot.Slot);
            ApplySlotData(slot, regenerated);
            ExecuteDb(() => Database.Update(slot));
            PersistPendingPvpTarget(slot);
        }

        private void ApplySlotData(BountySlotRecord target, BountySlotRecord source)
        {
            target.ResetTargetsCache();
            target.ObjectiveType = source.ObjectiveType;
            target.Rarity = source.Rarity;
            target.ContractKind = source.ContractKind;
            target.BoardMode = source.BoardMode;
            target.Status = BountySlotStatus.Available;
            target.ExpiresAt = source.ExpiresAt;
            target.AcceptedAt = null;
            target.CompletedAt = null;
            target.TreasureItemId = source.TreasureItemId;
            target.TreasureRewardGranted = source.TreasureRewardGranted;
            target.ScopeSubAreaId = source.ScopeSubAreaId;
            target.EffectiveZoneLevel = source.EffectiveZoneLevel;
            target.CycleRoute = source.CycleRoute;
            target.CycleCheckpoint = source.CycleCheckpoint;
            target.SeriesBatch = source.SeriesBatch;
            target.DisplayName = source.DisplayName;
            target.TargetId = source.TargetId;
            target.TargetCount = source.TargetCount;
            target.CurrentCount = source.CurrentCount;
            target.TargetsJsonStr = source.TargetsJsonStr;
            target.PendingPvpTarget = source.PendingPvpTarget;
        }

        internal static bool IsManualRefreshCandidate(BountySlotRecord slot)
        {
            if (slot == null)
                return false;

            if (slot.IsCycleMilestone)
                return false;

            if (slot.IsHuntingSeries)
                return false;

            return slot.Status == BountySlotStatus.Available ||
                   slot.Status == BountySlotStatus.Expired ||
                   (slot.IsExpired && slot.Status != BountySlotStatus.Active && slot.Status != BountySlotStatus.Completed);
        }

        internal static ulong CalculateManualRefreshCost(int zoneLevel, int refreshCountSinceReset)
        {
            if (refreshCountSinceReset <= 0)
                return 0;

            // SOLOFUS game design: fixed cost per zone level (no ×3 escalation).
            // The cost is the same for every paid refresh of the cycle; the cycle
            // resets to free after COMPLETIONS_FOR_FREE_REFRESH_RESET completions.
            // Tune via world_config.xml (BountyRefreshCostPerZoneLevel).
            var safeLevel = Math.Max(1, Math.Min(200, zoneLevel));
            var costPerLevel = Math.Max(0, Settings.BountyRefreshCostPerZoneLevel);
            return (ulong)safeLevel * (ulong)costPerLevel;
        }

        internal static BountyRefreshCounters ApplyCompletedContractToRefreshCounters(int refreshCountSinceReset, int completedCountSinceReset)
        {
            var nextCompleted = Math.Max(0, completedCountSinceReset) + 1;
            if (nextCompleted >= COMPLETIONS_FOR_FREE_REFRESH_RESET)
                return new BountyRefreshCounters(0, 0, true);

            return new BountyRefreshCounters(Math.Max(0, refreshCountSinceReset), nextCompleted, false);
        }

        private static string FormatKamas(ulong amount)
        {
            return string.Format(CultureInfo.GetCultureInfo("fr-FR"), "{0:N0}", amount);
        }

        private BountyRefreshStateRecord LoadRefreshState(int characterId, int subAreaId)
        {
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var record = ExecuteDb(() => Database.Query<BountyRefreshStateRecord>(
                "SELECT * FROM bounty_refresh_states WHERE CharacterId = @0 AND SubAreaId = @1 LIMIT 1",
                characterId,
                zoneSubAreaId).FirstOrDefault());

            if (record != null)
                return record;

            return new BountyRefreshStateRecord
            {
                CharacterId = characterId,
                SubAreaId = zoneSubAreaId,
                RefreshCountSinceReset = 0,
                CompletedCountSinceReset = 0,
                AbandonCountSinceReset = 0,
                UpdatedAt = DateTime.UtcNow
            };
        }

        private void SaveRefreshState(BountyRefreshStateRecord state)
        {
            if (state == null)
                return;

            state.SubAreaId = ResolveBountyZoneSubAreaId(state.SubAreaId);
            state.UpdatedAt = DateTime.UtcNow;

            if (state.Id > 0)
            {
                ExecuteDb(() => Database.Update(state));
                return;
            }

            try
            {
                ExecuteDb(() => Database.Insert(state));
            }
            catch
            {
                var existing = LoadRefreshState(state.CharacterId, state.SubAreaId);
                existing.RefreshCountSinceReset = state.RefreshCountSinceReset;
                existing.CompletedCountSinceReset = state.CompletedCountSinceReset;
                existing.AbandonCountSinceReset = state.AbandonCountSinceReset;
                existing.UpdatedAt = state.UpdatedAt;
                ExecuteDb(() => Database.Update(existing));
            }
        }

        private void RecordRefreshCompletion(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return;

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var state = LoadRefreshState(character.Id, zoneSubAreaId);
            var counters = ApplyCompletedContractToRefreshCounters(
                state.RefreshCountSinceReset,
                state.CompletedCountSinceReset);

            state.RefreshCountSinceReset = counters.RefreshCountSinceReset;
            state.CompletedCountSinceReset = counters.CompletedCountSinceReset;
            state.AbandonCountSinceReset = counters.ResetTriggered ? 0 : state.AbandonCountSinceReset;
            SaveRefreshState(state);

            if (counters.ResetTriggered)
            {
                Logger.Info("[BountySlotManager] Manual refresh reset unlocked for Character {0} in SubArea {1} after {2} completions",
                    character.Name, zoneSubAreaId, COMPLETIONS_FOR_FREE_REFRESH_RESET);
            }
        }

        internal static bool CanAbandonContract(int abandonCountSinceReset)
        {
            return Math.Max(0, abandonCountSinceReset) < MAX_ABANDONMENTS_PER_RESET;
        }

        private bool TryRecordAbandonment(Character character, int subAreaId)
        {
            if (character == null)
                return false;

            var state = LoadRefreshState(character.Id, subAreaId);
            if (!CanAbandonContract(state.AbandonCountSinceReset))
                return false;

            state.AbandonCountSinceReset++;
            state.UpdatedAt = DateTime.UtcNow;
            SaveRefreshState(state);
            return true;
        }

        private bool CanAbandon(Character character, int subAreaId)
        {
            if (character == null)
                return false;

            return CanAbandonContract(LoadRefreshState(character.Id, subAreaId).AbandonCountSinceReset);
        }

        /// <summary>
        /// Check if all contracts in a zone are completed (triggers refresh)
        /// </summary>
        public bool ShouldRefreshZone(Character character, int subAreaId)
        {
            if (character == null) return false;
            var slots = GetSlotsForZone(character, subAreaId);
            return HasCompletedBoard(slots.Count(s => s.Status == BountySlotStatus.Completed),
                BountyReputationService.GetRank(character, subAreaId));
        }

        internal static bool HasCompletedBoard(int completedSlotCount, int reputationRank)
        {
            return completedSlotCount >= BountyReputationService.GetBoardSlotCount(reputationRank);
        }

        internal static int GetActiveContractLimit(int reputationRank)
        {
            return BountyReputationService.GetBoardSlotCount(reputationRank);
        }

        internal static bool CanAcceptActiveContractCount(int activeContractCount, int reputationRank)
        {
            return activeContractCount < GetActiveContractLimit(reputationRank);
        }

        /// <summary>
        /// Global cap on active contracts across all zones (SOLOFUS game design:
        /// limits contract hoarding so accepting one is a real choice).
        /// Base from code (Settings.BountyGlobalActiveContractLimit); +1 when the
        /// contract zone reputation rank is at least GLOBAL_ACTIVE_BONUS_RANK.
        /// </summary>
        internal const int GLOBAL_ACTIVE_BONUS_RANK = 5;

        internal static int GetGlobalActiveContractLimit(int reputationRank)
        {
            var baseLimit = Math.Max(1, Settings.BountyGlobalActiveContractLimit);
            return reputationRank >= GLOBAL_ACTIVE_BONUS_RANK ? baseLimit + 1 : baseLimit;
        }

        internal static bool CanAcceptGlobalActiveContractCount(int totalActiveContractCount, int reputationRank)
        {
            return totalActiveContractCount < GetGlobalActiveContractLimit(reputationRank);
        }

        public static int CountActiveContractsForContractZone(IEnumerable<BountySlotRecord> activeContracts,
            BountySlotRecord contract)
        {
            if (activeContracts == null || contract == null)
                return 0;

            return activeContracts.Count(activeContract =>
                activeContract != null &&
                activeContract.Id != contract.Id &&
                activeContract.SubAreaId == contract.SubAreaId);
        }

        public bool IsContractAcceptanceBlockedByRouteChoice(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null)
                return false;

            var areaId = BountyReputationService.ResolveAreaId(contract.SubAreaId);
            var states = BountyCycleService.GetStates(character.Id, areaId);
            return IsAcceptanceBlockedByAreaCycleStates(contract, states);
        }

        /// <summary>
        /// Hunting uses the 1-10 series and never opens the legacy route-choice
        /// dialog (<see cref="BountyBoardDialogBuilder.BuildDialog"/>). A leftover
        /// Hunting Choice row must not block Atelier / Recolte / Guerre.
        /// </summary>
        internal static bool IsAcceptanceBlockedByAreaCycleStates(BountySlotRecord contract,
            IEnumerable<BountyCycleState> areaStates)
        {
            if (contract == null)
                return false;

            if (contract.IsHuntingSeries)
                return false;

            var blockingStates = (areaStates ?? Enumerable.Empty<BountyCycleState>())
                .Where(state => state != null && state.Category != BountyCycleCategory.Hunting);
            return BountyCycleService.IsNewContractBlockedByRouteChoice(blockingStates, contract.IsCycleMilestone);
        }

        /// <summary>
        /// Accept a bounty contract (change status to ACTIVE)
        /// </summary>
        public bool AcceptContract(Character character, int slotId)
        {
            var slot = ExecuteDb(() => Database.Query<BountySlotRecord>($"SELECT * FROM bounty_slots WHERE Id = {slotId}").FirstOrDefault());

            if (slot == null)
            {
                Logger.Warn("[BountySlotManager] Slot {0} not found", slotId);
                return false;
            }

            if (slot.CharacterId != character.Id)
            {
                Logger.Warn("[BountySlotManager] Slot {0} does not belong to Character {1}", slotId, character.Id);
                return false;
            }

            if (IsContractAcceptanceBlockedByRouteChoice(character, slot))
            {
                Logger.Warn("[BountySlotManager] Character {0} must choose a cycle route before accepting slot {1}",
                    character.Id, slotId);
                character.SendServerMessage(
                    "Progression en attente : retournez voir le recruteur pour choisir votre voie.",
                    System.Drawing.Color.Goldenrod);
                return false;
            }

            if (IsWarBountyObjective(slot.ObjectiveTypeEnum) && !CanAccessWarBounties(character))
            {
                character.SendServerMessage("Les Primes de guerre sont accessibles à partir du niveau 20, hors Incarnam.",
                    System.Drawing.Color.Red);
                Logger.Warn("[BountySlotManager] Refused war bounty slot {0} for Character {1}: level={2}, area={3}",
                    slotId, character.Id, character.Level, character.Map?.Area?.Id ?? 0);
                return false;
            }

            // Auto-fix status mismatch: if status is Expired but time hasn't passed, refresh it
            if (slot.Status == BountySlotStatus.Expired && !slot.IsExpired)
            {
                Logger.Info("[BountySlotManager] Auto-refreshing slot {0} due to status mismatch (status=Expired, time OK)", slotId);
                if (TryResolveRegenerationPool(character, slot, out var poolSubAreaId, out var scopeSubAreaId, out var monsters) &&
                    monsters.Count > 0)
                {
                    var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
                    RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);
                }
            }

            // Auto-heal corrupted targets: monsterId=0 means the TargetsJson was wiped
            // (e.g. missing column during migration, stale cache after worldserver restart).
            // Regenerate from the current zone monster pool so the grimoire shows real names.
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters &&
                (slot.Targets.Count == 0 || slot.Targets.All(t => t.MonsterId == 0)))
            {
                Logger.Warn("[BountySlotManager] Slot {0} has corrupted targets (monsterId=0), auto-regenerating", slotId);
                if (TryResolveRegenerationPool(character, slot, out var healPoolSubAreaId, out var healScopeSubAreaId, out var healMonsters) &&
                    healMonsters.Count > 0)
                {
                    var monsters = healMonsters;
                    var scopeSubAreaId = healScopeSubAreaId;
                    var targetCount = BountySlotRecord.GetTargetCountForRarity(slot.Rarity);
                    var (minKills, maxKills) = BountySlotRecord.GetKillRangeForRarity(slot.Rarity);
                    var familyPool = SelectMonsterFamilyPool(monsters, ResolveMonsterFamilyId, targetCount, Rng);
                    var newTargets = GenerateTargets(familyPool, targetCount, minKills, maxKills);
                    if (newTargets.Count == 0)
                        newTargets = GenerateTargets(monsters, targetCount, minKills, maxKills);
                    if (newTargets.Count > 0)
                    {
                        slot.Targets = newTargets;
                        slot.DisplayName = GenerateMultiTargetContractName(slot.Rarity,
                            SelectMonsterBountySubAreas(healPoolSubAreaId, slot.Rarity, newTargets.Count, scopeSubAreaId));
                        slot.ExpiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
                        ExecuteDb(() => Database.Update(slot));
                        Logger.Info("[BountySlotManager] Slot {0} regenerated with {1} targets: [{2}]",
                            slotId, newTargets.Count, string.Join(",", newTargets.Select(t => t.MonsterId)));
                    }
                }
            }

            if (slot.Status != BountySlotStatus.Available)
            {
                Logger.Warn("[BountySlotManager] Slot {0} is not available (status: {1})", slotId, slot.Status);
                return false;
            }

            if (slot.IsExpired)
            {
                Logger.Warn("[BountySlotManager] Slot {0} has expired", slotId);
                return false;
            }

            var activeContracts = GetActiveContracts(character);
            var globalActiveCount = activeContracts.Count;
            var reputationRank = BountyReputationService.GetRank(character, slot.SubAreaId);
            if (!CanAcceptGlobalActiveContractCount(globalActiveCount, reputationRank))
            {
                var globalLimit = GetGlobalActiveContractLimit(reputationRank);
                Logger.Warn("[BountySlotManager] Character {0} already has {1} active bounty contracts in total; refusing slot {2}",
                    character.Name, globalActiveCount, slotId);
                character.SendServerMessage(
                    $"Vous avez déjà {globalActiveCount}/{globalLimit} contrats de prime actifs au total. Terminez ou abandonnez une prime avant d'en accepter une nouvelle.",
                    System.Drawing.Color.Red);
                return false;
            }

            var activeContractsInZone = CountActiveContractsForContractZone(activeContracts, slot);
            var activeContractLimit = GetActiveContractLimit(reputationRank);
            if (!CanAcceptActiveContractCount(activeContractsInZone, reputationRank))
            {
                Logger.Warn("[BountySlotManager] Character {0} already has {1} active bounty contracts in zone {2}; refusing slot {3}",
                    character.Name, activeContractsInZone, slot.SubAreaId, slotId);
                character.SendServerMessage(
                    $"Vous avez déjà {activeContractLimit} contrats de prime actifs dans cette zone. Terminez ou abandonnez une prime de cette zone avant d'en accepter une autre.",
                    System.Drawing.Color.Red);
                return false;
            }

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon &&
                activeContracts.Any(contract =>
                    contract.Id != slot.Id &&
                    contract.SubAreaId == slot.SubAreaId &&
                    contract.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon &&
                    !contract.IsObjectiveComplete))
            {
                Logger.Warn("[BountySlotManager] Character {0} already has an active dungeon bounty in zone {1}; refusing slot {2}",
                    character.Name, slot.SubAreaId, slotId);
                return false;
            }

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
            {
                if (character.AlignmentSide == DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_NEUTRAL)
                {
                    character.SendServerMessage("Vous devez avoir un alignement (Bonta ou Brakmar) pour accepter une Prime de guerre.",
                        System.Drawing.Color.Red);
                    return false;
                }

                if (!character.PvPEnabled)
                {
                    character.SendServerMessage("Vous devez activer vos ailes d'alignement pour accepter une Prime de guerre.",
                        System.Drawing.Color.Red);
                    return false;
                }

            }

            if (IsWarBountyObjective(slot.ObjectiveTypeEnum) &&
                activeContracts.Any(c => IsWarBountyObjective(c.ObjectiveTypeEnum) && c.Id != slot.Id))
            {
                character.SendServerMessage("Vous avez deja une Prime de guerre active. Terminez-la ou abandonnez-la avant d'en accepter une nouvelle.",
                    System.Drawing.Color.Red);
                return false;
            }

            if (!CraftSupplyCatalog.CanOffer(character, slot))
            {
                character.SendServerMessage("Cette commande demande un niveau de métier ou un approvisionnement encore inaccessible. Revenez au tableau pour une commande adaptée.");
                return false;
            }

            slot.Status = BountySlotStatus.Active;
            slot.AcceptedAt = DateTime.UtcNow;
            ExecuteDb(() => Database.Update(slot));

            // Update cache
            InvalidateCache(character.Id, slot.SubAreaId);

            Logger.Info("[BountySlotManager] Character {0} accepted bounty contract: {1}",
                character.Name, slot.DisplayName);

            // SOLOFUS: Send bounty as quest to grimoire
            BountyQuestBridge.OnBountyAccepted(character, slot);
            BountyReputationService.SendCurrentZoneUiOverlay(character);

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
            {
                var pvpRecord = BountyPvpTargetManager.GetTargetForSlot(slot.Id);
                if (pvpRecord != null && pvpRecord.Status == BountyPvpTargetStatus.Spawned)
                {
                    if (character.AlignmentSide == (DofusProtocol.Enums.AlignmentSideEnum)pvpRecord.TargetAlignmentSide)
                    {
                        pvpRecord.TargetAlignmentSide = (int)(character.AlignmentSide == DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_ANGEL
                            ? DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_EVIL
                            : DofusProtocol.Enums.AlignmentSideEnum.ALIGNMENT_ANGEL);
                        ExecuteDb(() => Database.Update(pvpRecord));
                    }

                    BountyPvpTargetManager.SpawnTarget(character, slot);
                }
            }

            return true;
        }

        /// <summary>
        /// Regenerate targets for a slot whose TargetsJson was corrupted (all MonsterId=0).
        /// Called automatically when BountyQuestBridge builds quest data for the grimoire,
        /// so even already-active contracts get fixed without manual intervention.
        /// </summary>
        public void HealCorruptedSlotTargets(Character character, BountySlotRecord slot)
        {
            if (character == null || slot == null)
                return;
            if (slot.ObjectiveTypeEnum != BountyObjectiveType.DefeatMonsters)
                return;
            if (slot.Targets.Count == 0 || !slot.Targets.All(t => t.MonsterId <= 0))
                return;

            // SOLOFUS: heal world-scope slots against their destination pool.
            if (!TryResolveRegenerationPool(character, slot, out var poolSubAreaId, out var scopeSubAreaId, out var monsters))
            {
                Logger.Warn("[BountySlotManager] HealCorruptedSlotTargets: no destination for world slot {0}", slot.Id);
                return;
            }
            if (monsters.Count == 0)
            {
                Logger.Warn("[BountySlotManager] HealCorruptedSlotTargets: no monsters in zone for slot {0}", slot.Id);
                return;
            }

            var targetCount = BountySlotRecord.GetTargetCountForRarity(slot.Rarity);
            var (minKills, maxKills) = BountySlotRecord.GetKillRangeForRarity(slot.Rarity);
            var familyPool = SelectMonsterFamilyPool(monsters, ResolveMonsterFamilyId, targetCount, Rng);
            var newTargets = GenerateTargets(familyPool, targetCount, minKills, maxKills);
            if (newTargets.Count == 0)
                newTargets = GenerateTargets(monsters, targetCount, minKills, maxKills);
            if (newTargets.Count == 0)
            {
                Logger.Warn("[BountySlotManager] HealCorruptedSlotTargets: GenerateTargets returned empty for slot {0}", slot.Id);
                return;
            }

            slot.Targets = newTargets;
            var subAreaIds = SelectMonsterBountySubAreas(poolSubAreaId, slot.Rarity, newTargets.Count, scopeSubAreaId);
            slot.DisplayName = GenerateMultiTargetContractName(slot.Rarity, subAreaIds);
            slot.ExpiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            ExecuteDb(() => Database.Update(slot));

            Logger.Info("[BountySlotManager] Healed slot {0}: regenerated {1} targets: [{2}], name={3}",
                slot.Id, newTargets.Count,
                string.Join(",", newTargets.Select(t => t.MonsterId)),
                slot.DisplayName);
        }

        /// <summary>
        /// SOLOFUS: resolve the monster pool + reward scope for regenerating a slot.
        /// World-scope slots regenerate against their destination sub-area (or a
        /// fresh draw from the level band) instead of the empty city board zone.
        /// Returns false when no pool can be resolved.
        /// </summary>
        private bool TryResolveRegenerationPool(Character character, BountySlotRecord slot,
            out int poolSubAreaId, out int scopeSubAreaId, out List<int> monsters)
        {
            poolSubAreaId = slot.SubAreaId;
            scopeSubAreaId = ResolveBountyPoolSubAreaId(slot.SubAreaId, character);
            monsters = GetMonstersInZone(poolSubAreaId, scopeSubAreaId);

            if (!IsWorldScopeZone(slot.SubAreaId))
                return true;

            var destination = slot.EffectiveSubAreaId;
            if (destination <= 0 || IsWorldScopeZone(destination))
                destination = ResolveWorldScopeDestinationSubAreaIds(character, slot.SubAreaId, 1)
                    .FirstOrDefault();
            if (destination <= 0 || IsWorldScopeZone(destination))
                return false;

            poolSubAreaId = destination;
            scopeSubAreaId = destination;
            monsters = GetMonstersInZone(destination);
            return true;
        }

        /// <summary>
        /// Record progress on a bounty contract (called when killing monsters)
        /// Multi-target aware: checks all targets in the contract
        /// </summary>
        public void RecordMonsterKill(Character character, int monsterId)
        {
            var activeContracts = GetActiveContracts(character);

            // Filter contracts that have this monster as a target (multi-target aware)
            var matchingContracts = activeContracts
                .Where(c => c.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters 
                         && !c.IsObjectiveComplete
                         && c.Targets.Any(t => t.MonsterId == monsterId && !t.IsComplete))
                .ToList();

            foreach (var contract in matchingContracts)
            {
                // Find the specific target for this monster
                var target = contract.Targets.FirstOrDefault(t => t.MonsterId == monsterId && !t.IsComplete);
                if (target == null) continue;

                // Increment progress on the target
                target.CurrentCount++;

                // Sync to JSON and legacy fields
                contract.SyncTargetsToJson();
                ExecuteDb(() => Database.Update(contract));

                Logger.Debug("[BountySlotManager] Character {0} progress on bounty target: {1} ({2}/{3})",
                    character.Name, 
                    MonsterManager.Instance.GetTemplate(monsterId)?.Name ?? $"Monster#{monsterId}",
                    target.CurrentCount, 
                    target.TargetCount);

                var allObjectivesComplete = contract.IsObjectiveComplete;

                if (!allObjectivesComplete)
                {
                    // SOLOFUS: Update quest objective progress in grimoire
                    BountyQuestBridge.OnBountyProgressUpdated(character, contract);
                }

                if (target.IsComplete && !allObjectivesComplete)
                {
                    var targetIndex = contract.Targets.IndexOf(target);
                    BountyQuestBridge.OnBountyObjectiveCompleted(character, contract, targetIndex, refreshFollowedTracker: false);
                }

                // Check if ALL objectives are complete
                if (allObjectivesComplete)
                {
                    CompleteContract(character, contract);
                }
            }
        }

        /// <summary>
        /// Record completion of a dungeon for bounty tracking.
        /// Called when a player wins a fight against a boss in a dungeon map.
        /// </summary>
        public void RecordDungeonCompletion(Character character, int dungeonId)
        {
            var activeContracts = GetActiveContracts(character);

            var matchingContracts = activeContracts
                .Where(c => c.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon
                         && !c.IsObjectiveComplete
                         && c.Targets.Any(t => t.MonsterId == dungeonId && !t.IsComplete))
                .ToList();

            foreach (var contract in matchingContracts)
            {
                var target = contract.Targets.FirstOrDefault(t => t.MonsterId == dungeonId && !t.IsComplete);
                if (target == null) continue;

                target.CurrentCount = target.TargetCount;

                contract.SyncTargetsToJson();
                ExecuteDb(() => Database.Update(contract));

                CompleteContract(character, contract);
            }
        }

        /// <summary>
        /// Passive progress for harvest contracts (SOLOFUS): auto-credits the
        /// target when the character harvests a matching resource. The harvested
        /// items stay in the player's inventory (the contract rewards the activity,
        /// not the delivery). The board turn-in remains available for resources
        /// obtained another way (e.g. bought at the HDV).
        /// Toggle: world_config.xml (BountyPassiveHarvestCraftProgress).
        /// </summary>
        public void RecordHarvest(Character character, int itemId, int quantity)
        {
            if (!Settings.BountyPassiveHarvestCraftProgress || character == null || itemId <= 0 || quantity <= 0)
                return;

            var matchingContracts = GetActiveContracts(character)
                .Where(c => c.ObjectiveTypeEnum == BountyObjectiveType.HarvestItems
                         && !c.IsObjectiveComplete
                         && c.Targets.Any(t => t.MonsterId == itemId && !t.IsComplete))
                .ToList();

            foreach (var contract in matchingContracts)
            {
                var target = contract.Targets.FirstOrDefault(t => t.MonsterId == itemId && !t.IsComplete);
                if (target != null)
                    ApplyItemTargetProgress(character, contract, target, quantity);
            }
        }

        /// <summary>
        /// Passive progress for craft contracts (SOLOFUS): auto-credits the target
        /// when the character crafts a matching item. The event only fires for the
        /// crafter, so the self-crafted rule is enforced by construction. Crafted
        /// items are NOT consumed. Toggle: world_config.xml
        /// (BountyPassiveHarvestCraftProgress).
        /// </summary>
        public void RecordCraft(Character character, int itemId, int quantity)
        {
            if (!Settings.BountyPassiveHarvestCraftProgress || character == null || itemId <= 0 || quantity <= 0)
                return;

            var matchingContracts = GetActiveContracts(character)
                .Where(c => c.ObjectiveTypeEnum == BountyObjectiveType.CraftItems
                         && !c.IsObjectiveComplete
                         && c.Targets.Any(t => t.MonsterId == itemId && !t.IsComplete))
                .ToList();

            foreach (var contract in matchingContracts)
            {
                var target = contract.Targets.FirstOrDefault(t => t.MonsterId == itemId && !t.IsComplete);
                if (target != null)
                    ApplyItemTargetProgress(character, contract, target, quantity);
            }
        }

        /// <summary>
        /// Credit item progress on a single harvest/craft target, capped at the
        /// target requirement, then update the grimoire and complete if done.
        /// Mirrors the kill-tracking flow (RecordMonsterKill).
        /// </summary>
        private void ApplyItemTargetProgress(Character character, BountySlotRecord contract, BountyTarget target, int amount)
        {
            var remaining = Math.Max(0, target.TargetCount - target.CurrentCount);
            var credit = Math.Min(amount, remaining);
            if (credit <= 0)
                return;

            target.CurrentCount += credit;
            contract.SyncTargetsToJson();
            ExecuteDb(() => Database.Update(contract));

            Logger.Debug("[BountySlotManager] Character {0} passive progress on bounty target: {1} ({2}/{3})",
                character.Name, target.MonsterId, target.CurrentCount, target.TargetCount);

            var allObjectivesComplete = contract.IsObjectiveComplete;

            if (!allObjectivesComplete)
                BountyQuestBridge.OnBountyProgressUpdated(character, contract);

            if (target.IsComplete && !allObjectivesComplete)
            {
                var targetIndex = contract.Targets.IndexOf(target);
                BountyQuestBridge.OnBountyObjectiveCompleted(character, contract, targetIndex, refreshFollowedTracker: false);
            }

            if (allObjectivesComplete)
                CompleteContract(character, contract);
        }

        public void RecordKolizeumWin(Character character, int arenaMode)
        {
            if (character == null)
                return;

            var normalizedMode = NormalizeKolizeumMode(arenaMode);
            var objectiveType = GetKolizeumObjectiveTypeForMode(normalizedMode);
            var activeContracts = GetActiveContracts(character);

            var matchingContracts = activeContracts
                .Where(c => c.ObjectiveTypeEnum == objectiveType
                         && !c.IsObjectiveComplete
                         && c.Targets.Any(t => t.MonsterId == normalizedMode && !t.IsComplete))
                .ToList();

            foreach (var contract in matchingContracts)
            {
                var target = contract.Targets.FirstOrDefault(t => t.MonsterId == normalizedMode && !t.IsComplete);
                if (target == null)
                    continue;

                target.CurrentCount = Math.Min(target.TargetCount, target.CurrentCount + 1);
                contract.SyncTargetsToJson();
                ExecuteDb(() => Database.Update(contract));

                BountyPvpTargetManager.GrantWinnerReward(character, contract);
                if (contract.IsObjectiveComplete)
                {
                    CompleteContract(character, contract);
                    continue;
                }

                BountyQuestBridge.OnBountyProgressUpdated(character, contract);
                BountyReputationService.SendCurrentZoneUiOverlay(character);
            }
        }

        internal bool TryEnsurePvpTarget(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null || contract.Id <= 0 ||
                contract.ObjectiveTypeEnum != BountyObjectiveType.PvpHunt ||
                contract.Status != BountySlotStatus.Active)
                return false;

            var current = BountyPvpTargetManager.GetTargetForSlot(contract.Id);
            if (current != null && current.Status == BountyPvpTargetStatus.Spawned &&
                BountyPvpTargetManager.SpawnTarget(character, contract) != null)
                return true;

            for (var attempt = 0; attempt < 8; attempt++)
            {
                var generated = GeneratePvpHuntSlot(character.Id, contract.SubAreaId, contract.Slot,
                    contract.Rarity, contract.ExpiresAt, contract.ScopeSubAreaId);
                if (generated?.PendingPvpTarget == null)
                    continue;

                contract.PendingPvpTarget = generated.PendingPvpTarget;
                if (!PersistPendingPvpTarget(contract))
                {
                    contract.PendingPvpTarget = null;
                    continue;
                }

                if (BountyPvpTargetManager.SpawnTarget(character, contract) != null)
                    return true;
            }

            contract.PendingPvpTarget = null;
            Logger.Warn("[BountySlotManager] Could not ensure a PVP target for active slot {0}", contract.Id);
            return false;
        }

        public void RecordPvpHuntWin(Character character, BountySlotRecord contract)
        {
            if (character == null || contract == null ||
                contract.ObjectiveTypeEnum != BountyObjectiveType.PvpHunt ||
                contract.Status != BountySlotStatus.Active)
                return;

            var target = contract.Targets.FirstOrDefault();
            var requiredWins = contract.CycleRoute == BountyCycleRoute.WarTracker.ToString() &&
                               contract.CycleCheckpoint == (int)BountyCycleCheckpoint.Finale
                ? 2
                : 1;
            if (target == null || target.TargetCount != requiredWins)
            {
                target = new BountyTarget(0, requiredWins);
                contract.Targets = new List<BountyTarget> { target };
            }

            target.CurrentCount = Math.Min(target.TargetCount, target.CurrentCount + 1);
            contract.SyncTargetsToJson();
            ExecuteDb(() => Database.Update(contract));

            var previousTarget = BountyPvpTargetManager.GetTargetForSlot(contract.Id);
            BountyPvpTargetManager.DespawnTarget(contract);
            if (contract.IsObjectiveComplete)
            {
                CompleteContract(character, contract);
                return;
            }

            BountySlotRecord generated = null;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var candidate = GeneratePvpHuntSlot(character.Id, contract.SubAreaId, contract.Slot,
                    contract.Rarity, contract.ExpiresAt, contract.ScopeSubAreaId);
                var candidateTarget = candidate?.PendingPvpTarget;
                if (candidateTarget != null && (previousTarget == null ||
                    candidateTarget.TargetMapId != previousTarget.TargetMapId ||
                    candidateTarget.TargetCellId != previousTarget.TargetCellId ||
                    candidateTarget.TargetBreed != previousTarget.TargetBreed ||
                    !string.Equals(candidateTarget.TargetName, previousTarget.TargetName,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    generated = candidate;
                    break;
                }
            }

            if (generated == null)
            {
                Logger.Warn("[BountySlotManager] Could not generate a distinct second PVP target for slot {0}",
                    contract.Id);
                var restored = BountyPvpTargetManager.TryRestoreTarget(character, contract, previousTarget);
                if (!restored)
                    restored = TryEnsurePvpTarget(character, contract);
                if (!restored)
                    Logger.Error("[BountySlotManager] PVP target recovery is pending for slot {0}; the login recovery path must retry it",
                        contract.Id);
                BountyQuestBridge.OnBountyProgressUpdated(character, contract);
                BountyReputationService.SendCurrentZoneUiOverlay(character);
                return;
            }

            contract.PendingPvpTarget = generated.PendingPvpTarget;
            var persisted = PersistPendingPvpTarget(contract);
            var targetReady = persisted && BountyPvpTargetManager.SpawnTarget(character, contract) != null;
            if (!targetReady)
            {
                // The old target has already been removed from the world. Keep
                // the active contract recoverable instead of leaving it without
                // any target when persistence or spawning fails.
                contract.PendingPvpTarget = null;
                targetReady = BountyPvpTargetManager.TryRestoreTarget(character, contract, previousTarget);
                if (!targetReady)
                    targetReady = TryEnsurePvpTarget(character, contract);
                if (!targetReady)
                    Logger.Error("[BountySlotManager] PVP target recovery is pending for slot {0}; the login recovery path must retry it",
                        contract.Id);
            }
            BountyQuestBridge.OnBountyProgressUpdated(character, contract);
            BountyReputationService.SendCurrentZoneUiOverlay(character);
            Logger.Info("[BountySlotManager] PVP tracker finale advanced for Character {0}: {1}/{2}, second target {3}",
                character.Id, target.CurrentCount, target.TargetCount,
                targetReady ? "generated" : "queued for recovery");
        }

        /// <summary>
        /// Complete a bounty contract and give reward
        /// </summary>
        internal void CompleteContract(Character character, BountySlotRecord contract,
            Action<BountySlotRecord> onMarkedCompleted = null)
        {
            if (contract == null)
                return;

            if (contract.Status == BountySlotStatus.Completed && contract.CompletedAt.HasValue)
            {
                TryDeliverPendingTreasureReward(character, contract);
                return;
            }

            if (contract.IsHuntingSeries)
            {
                var state = BountyHuntingSeriesService.Get(character.Id,
                    GetAreaIdFromSubArea(ResolveBoardZoneSubAreaId(contract.SubAreaId)));
                if (!BountyCampaign.CanComplete(state, contract))
                {
                    Logger.Warn("[BountyCampaign] Rejected stale completion Character={0}, Slot={1}, Batch={2}",
                        character.Id, contract.Id, contract.SeriesBatch);
                    return;
                }
            }

            var isWarBounty = IsWarBountyObjective(contract.ObjectiveTypeEnum);
            contract.Status = BountySlotStatus.Completed;
            contract.CompletedAt = DateTime.UtcNow;
            contract.TreasureRewardGranted = isWarBounty;
            ExecuteDb(() => Database.Update(contract));

            // Invalidate the active-contract cache before the slower reward and
            // quest work, so the board can remove the completed card immediately.
            InvalidateCache(character.Id, contract.SubAreaId);
            onMarkedCompleted?.Invoke(contract);

            // SOLOFUS: Send quest completion to grimoire
            BountyQuestBridge.OnBountyCompleted(character, contract);

            var huntingSeriesContract = contract.IsHuntingSeries;
            var huntingSeriesMilestone = huntingSeriesContract &&
                IsHuntingSeriesMilestoneCompletion(character, contract);
            if (!isWarBounty)
            {
                // PvP bounty rewards are handled by RewardWinner — skip standard rewards to avoid double-giving
                if (!TryDeliverPendingTreasureReward(character, contract))
                {
                    character.SendServerMessage(
                        "La recompense coffre de cette prime est temporairement indisponible. Elle sera retentee a la prochaine ouverture du tableau.");
                }
                BountyCompletionRewardService.GrantReward(character, contract);
                if (huntingSeriesMilestone)
                    BountyCompletionRewardService.GrantHuntingSeriesMilestoneBonus(character, contract);
                BountyCraftProgressionService.TryGrantCraftJobExperience(character, contract);
            }

            RecordRefreshCompletion(character, contract.SubAreaId);

            var milestoneOfferCreated = false;
            var wasCycleMilestone = contract.IsCycleMilestone;
            BountyCycleState cycleState = null;
            if (!huntingSeriesContract)
                BountyCycleService.EnsureAreaInitialized(character, contract.SubAreaId);
            if (BountyContractCompletionService.TryRecordCompletion(character, contract))
            {
                BountyReputationService.RecordCompletion(character, contract, sendOverlay: false);
                if (huntingSeriesContract)
                {
                    AdvanceHuntingSeriesAfterCompletion(character, contract);
                }
                else
                {
                    cycleState = contract.IsCycleMilestone
                        ? BountyCycleService.RecordMilestoneCompletion(character, contract)
                        : BountyCycleService.RecordNormalCompletion(character, contract);
                    if (wasCycleMilestone)
                    {
                        contract.CycleRoute = null;
                        contract.CycleCheckpoint = (int)BountyCycleCheckpoint.None;
                        ExecuteDb(() => Database.Update(contract));
                    }
                }
                character.Client?.RefreshBountyAchievementProgressSnapshot();
                character.Achievement.OnBountyContractCompleted();
                if (!huntingSeriesContract)
                    milestoneOfferCreated = EnsurePendingCycleMilestone(character, cycleState, contract);
            }

            // Check if all contracts in zone are complete -> refresh
            if (!huntingSeriesContract && !milestoneOfferCreated)
                CheckAndRefreshZone(character, contract.SubAreaId);

            BountyReputationService.SendCurrentZoneUiOverlay(character);

            character.SaveLater();
        }

        private bool IsHuntingSeriesMilestoneCompletion(Character character,
            BountySlotRecord completedContract)
        {
            if (character == null || completedContract == null ||
                !completedContract.IsHuntingSeries || completedContract.IsHuntingSeriesFinal)
                return false;

            var zoneSubAreaId = ResolveBountyZoneSubAreaId(completedContract.SubAreaId);
            var slots = LoadSlotsFromDb(character.Id, zoneSubAreaId, BountyBoardMode.Hunting);
            return slots.Count(slot => slot != null && slot.IsHuntingSeries &&
                !slot.IsHuntingSeriesFinal &&
                slot.SeriesBatch == completedContract.SeriesBatch &&
                slot.Status == BountySlotStatus.Completed) >= 3;
        }

        /// <summary>
        /// Dispatch milestone offer generation based on the completed contract's objective type.
        /// Type-specific milestones take priority; zone milestone acts as fallback for all types.
        /// </summary>
		public bool EnsurePendingCycleMilestone(Character character, BountyCycleState state, BountySlotRecord preferredSlot = null,
			BountyObjectiveType? gladiatorObjectiveType = null)
		{
			if (character == null || state == null || !state.Route.HasValue || (state.PendingCheckpoint != BountyCycleCheckpoint.Special && state.PendingCheckpoint != BountyCycleCheckpoint.Finale))
			{
				return false;
			}
			int num = preferredSlot?.SubAreaId ?? (character.Map?.SubArea?.Id).GetValueOrDefault();
			if (num <= 0)
			{
				return false;
			}
			BountyBoardMode boardModeForCycleCategory = GetBoardModeForCycleCategory(state.Category);
			List<BountySlotRecord> slotsForZone = GetSlotsForZone(character, num, boardModeForCycleCategory);
			BountySlotRecord bountySlotRecord = slotsForZone.FirstOrDefault((BountySlotRecord slot) => slot.IsCycleMilestone && slot.CycleCheckpoint == (int)state.PendingCheckpoint && string.Equals(slot.CycleRoute, state.Route.Value.ToString(), StringComparison.OrdinalIgnoreCase));
			if (bountySlotRecord != null)
			{
				return true;
			}
			if (state.Route.Value == BountyCycleRoute.WarGladiator &&
				(!gladiatorObjectiveType.HasValue || !IsKolizeumBountyObjective(gladiatorObjectiveType.Value)))
			{
				Logger.Info("[BountySlotManager] Cycle milestone waiting for Gladiator mode: Character={0}, Area={1}, Category={2}, Step={3}, Route={4}, Checkpoint={5}",
					character.Id, state.AreaId, state.Category, state.Step, state.Route, state.PendingCheckpoint);
				return true;
			}
			BountySlotRecord target = preferredSlot ?? (from slot in slotsForZone
				where slot.Status == BountySlotStatus.Available || slot.Status == BountySlotStatus.Expired
				orderby slot.Slot
				select slot).FirstOrDefault();
			if (target == null)
			{
				return false;
			}
			BountySlotRecord bountySlotRecord2 = GenerateCycleMilestoneSlot(character, target, state.Route.Value, state.PendingCheckpoint, gladiatorObjectiveType);
			if (bountySlotRecord2 == null)
			{
				Logger.Warn("[BountySlotManager] Could not generate cycle milestone for Character {0}, route {1}, checkpoint {2}", character.Id, state.Route, state.PendingCheckpoint);
				return false;
			}
			bountySlotRecord2.BoardMode = target.BoardMode ?? boardModeForCycleCategory;
			ApplySlotData(target, bountySlotRecord2);
			ExecuteDb(() => base.Database.Update(target));
			PersistPendingPvpTarget(target);
			InvalidateCache(character.Id, target.SubAreaId);
			Logger.Info("[BountySlotManager] Cycle milestone generated for Character {0}: route={1}, checkpoint={2}, slot={3}, rarity={4}", character.Id, state.Route, state.PendingCheckpoint, target.Id, target.Rarity);
			return true;
		}

		public bool HasPendingCycleMilestone(Character character, BountyCycleState state, int subAreaId)
		{
			if (character == null || state == null || !state.Route.HasValue || subAreaId <= 0)
				return false;

			return GetSlotsForZone(character, subAreaId, GetBoardModeForCycleCategory(state.Category))
				.Any(slot => slot.IsCycleMilestone &&
					slot.CycleCheckpoint == (int)state.PendingCheckpoint &&
					string.Equals(slot.CycleRoute, state.Route.Value.ToString(), StringComparison.OrdinalIgnoreCase));
		}

		private BountySlotRecord GenerateCycleMilestoneSlot(Character character, BountySlotRecord target, BountyCycleRoute route,
			BountyCycleCheckpoint checkpoint, BountyObjectiveType? gladiatorObjectiveType = null)
		{
			BountyCycleContractPlan plan = BountyCycleService.BuildContractPlan(route, checkpoint);
			int scopeSubAreaId = ResolveBountyPoolSubAreaId(target.SubAreaId, character);
			int areaIdFromSubArea = GetAreaIdFromSubArea(target.SubAreaId);
			int rank = BountyReputationService.GetRank(character.Id, areaIdFromSubArea);
			BountyRarity milestoneMinimumRarity = BountyCycleService.GetMilestoneMinimumRarity(checkpoint, rank);
			BountyRarity rarity = BountyReputationService.RollRarity(Rng, rank);
			if (rarity < milestoneMinimumRarity)
			{
				rarity = milestoneMinimumRarity;
			}
			BountyObjectiveType bountyObjectiveType = plan.ObjectiveType;
			bool predatorFallback = route == BountyCycleRoute.HuntingDungeonAssault &&
				!HasDungeonInZone(target.SubAreaId, scopeSubAreaId);
			if (route == BountyCycleRoute.WarGladiator)
			{
				if (!gladiatorObjectiveType.HasValue || !IsKolizeumBountyObjective(gladiatorObjectiveType.Value))
					return null;
				bountyObjectiveType = gladiatorObjectiveType.Value;
			}
			if (route == BountyCycleRoute.HuntingDungeonAssault && checkpoint == BountyCycleCheckpoint.Finale && predatorFallback)
			{
				bountyObjectiveType = BountyObjectiveType.DefeatMonsters;
			}
			List<int> monstersInZone = GetMonstersInZone(target.SubAreaId, scopeSubAreaId);
			BountySlotRecord bountySlotRecord = CreateSlotForObjective(bountyObjectiveType, character.Id, target.SubAreaId, target.Slot, monstersInZone, rarity, DateTime.UtcNow.AddHours(2.0), null, null, null, null, null, 0, scopeSubAreaId, allowFallbackObjectiveTypes: false);
			if (bountySlotRecord == null)
			{
				return null;
			}
			switch (bountyObjectiveType)
			{
			case BountyObjectiveType.DefeatMonsters:
			{
				int num = predatorFallback ? 1 : plan.TargetCount;
				List<int> sourceMonsters = monstersInZone;
				if (route == BountyCycleRoute.HuntingDungeonAssault && !predatorFallback)
				{
					sourceMonsters = GetDungeonMonsterIds(GetDungeonForSubArea(target.SubAreaId, scopeSubAreaId))
						.Concat(monstersInZone).Distinct().ToList();
				}
				List<int> list3;
				if (predatorFallback)
				{
					int predatorId = SelectHighestLevelMonsterId(sourceMonsters);
					list3 = predatorId > 0 ? new List<int> { predatorId } : new List<int>();
				}
				else
				{
					List<int> first = SelectMonsterFamilyPool(sourceMonsters, ResolveMonsterFamilyId, num, Rng);
					list3 = first.Concat(sourceMonsters).Distinct().Take(num).ToList();
				}
				if (list3.Count == 0)
				{
					return null;
				}
				int quantity = predatorFallback
					? (checkpoint == BountyCycleCheckpoint.Finale ? 4 : 2)
					: plan.QuantityPerTarget;
				bountySlotRecord.Targets = list3.Select((int monsterId) => new BountyTarget(monsterId, quantity)).ToList();
				break;
			}
			case BountyObjectiveType.HarvestItems:
			{
				List<BountyZoneItemsResolver.HarvestableItemTarget> harvestableTargetsForCharacter = GetHarvestableTargetsForCharacter(character, target.SubAreaId);
				List<int> targetIds = SelectGatheringTargetIds(harvestableTargetsForCharacter, plan.TargetCount, null, null, Rng);
				if (targetIds.Count == 0)
				{
					return null;
				}
				Dictionary<int, BountyZoneItemsResolver.HarvestableItemTarget> byItem = (from item in harvestableTargetsForCharacter
					group item by item.ItemId).ToDictionary((IGrouping<int, BountyZoneItemsResolver.HarvestableItemTarget> group) => group.Key, (IGrouping<int, BountyZoneItemsResolver.HarvestableItemTarget> group) => group.First());
				bountySlotRecord.Targets = targetIds.Select(delegate(int itemId)
				{
					BountyZoneItemsResolver.HarvestableItemTarget harvestableTarget = GetHarvestableTarget(byItem, itemId);
					int num2 = RollGatheringQuantityForRarity(rarity, Rng) * plan.QuantityPerTarget;
					var itemTemplate = ItemManager.Instance.TryGetTemplate(itemId);
					int targetCount = ((itemTemplate == null) ? num2 : LimitGatheringQuantityByPods(num2, character.Inventory.WeightTotal, itemTemplate.RealWeight, targetIds.Count));
					return new BountyTarget(itemId, targetCount);
				}).ToList();
				break;
			}
			case BountyObjectiveType.CraftItems:
			{
				List<CraftTargetCandidate> list = BuildCraftTargetCandidates(character, GetCraftableItemsForCharacter(character, target.SubAreaId, scopeSubAreaId));
				if (list.Count == 0)
				{
					return null;
				}
				int zoneLevel = ResolveBountyZoneLevel(target.SubAreaId, scopeSubAreaId);
				List<CraftTargetCandidate> zoneCandidates = GetCraftTargetsInZoneLevelBand(list, zoneLevel);
				if (zoneCandidates.Count == 0)
				{
					Logger.Warn("[BountySlotManager] Craft cycle for Character {0} in zone {1} has no craft target in the zone level band ({2})",
						character.Id, target.SubAreaId, zoneLevel);
					zoneCandidates = list;
				}
				List<CraftTargetCandidate> list2;
				if (route == BountyCycleRoute.CraftingMasterpiece && checkpoint == BountyCycleCheckpoint.Finale)
				{
					CraftMilestoneSetCandidate craftMilestoneSetCandidate = SelectLegendaryCraftMilestoneSet(BuildCompleteCraftMilestoneSets(zoneCandidates), zoneLevel, Rng);
					list2 = ((craftMilestoneSetCandidate.ItemSetId > 0) ? craftMilestoneSetCandidate.Targets : null);
				}
				else
				{
					list2 = null;
				}
				if (list2 == null || list2.Count == 0)
				{
					list2 = SelectCycleCraftTargets(
						zoneCandidates,
						zoneLevel,
						plan.TargetCount,
						preferComplex: route == BountyCycleRoute.CraftingMasterpiece,
						complexitySelector: candidate => JobManager.Instance.Recipes.TryGetValue(candidate.ItemId, out var recipe)
							? GetCraftComplexityScore(recipe)
							: 1.0);
				}
				bountySlotRecord.Targets = list2.Select(delegate(CraftTargetCandidate candidate)
				{
					RecipeRecord value;
					double num2 = (JobManager.Instance.Recipes.TryGetValue(candidate.ItemId, out value) ? GetCraftComplexityScore(value) : 1.0);
					int targetCount = route != BountyCycleRoute.CraftingBatchOrder
						? 1
						: AdjustBatchCraftQuantity(plan.QuantityPerTarget, num2);
					return new BountyTarget(candidate.ItemId, CraftSupplyCatalog.Quantity(character, candidate.ItemId, targetCount));
				}).ToList();
				break;
			}
			default:
				if (IsKolizeumBountyObjective(bountyObjectiveType))
				{
					bountySlotRecord.Targets = new List<BountyTarget>
					{
						new BountyTarget(GetKolizeumModeForObjective(bountyObjectiveType), plan.QuantityPerTarget)
					};
				}
				else if (bountyObjectiveType == BountyObjectiveType.PvpHunt && route == BountyCycleRoute.WarTracker)
				{
					bountySlotRecord.Targets = new List<BountyTarget>
					{
						new BountyTarget(0, plan.TargetCount)
					};
				}
				break;
			}
			bountySlotRecord.Rarity = rarity;
			bountySlotRecord.TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity);
			bountySlotRecord.DisplayName = "â˜… " + plan.DisplayName;
			if (predatorFallback)
			{
				bountySlotRecord.DisplayName = checkpoint == BountyCycleCheckpoint.Finale
					? "★ Finale : Prédateur dominant"
					: "★ Spécial : Prédateur dominant";
			}
			bountySlotRecord.CycleRoute = route.ToString();
			bountySlotRecord.CycleCheckpoint = (int)checkpoint;
			bountySlotRecord.SyncTargetsToJson();
			Logger.Info("[BountySlotManager] Cycle contract ready: Character={0}, Area={1}, Category={2}, Step={3}, Route={4}, Checkpoint={5}, Targets={6}, Fallback={7}, Rarity={8}",
				character.Id, areaIdFromSubArea, BountyCycleService.ResolveCategory(bountyObjectiveType),
				checkpoint == BountyCycleCheckpoint.Special ? 6 : 10, route, checkpoint,
				string.Join(",", bountySlotRecord.Targets.Select(item => item.MonsterId + "x" + item.TargetCount)),
				predatorFallback ? "no_suitable_dungeon" : "none", rarity);
			return bountySlotRecord;
		}

		private static List<int> GetDungeonMonsterIds(DungeonRecord dungeon)
		{
			if (dungeon?.MapIds == null || dungeon.MapIds.Length == 0)
				return new List<int>();

			var mapIds = new HashSet<int>(dungeon.MapIds);
			return MonsterManager.Instance.GetMonsterSpawns()
				.Where(spawn => !spawn.IsDisabled && spawn.MapId.HasValue && mapIds.Contains(spawn.MapId.Value))
				.Select(spawn => spawn.MonsterId)
				.Where(IsBountyEligibleMonster)
				.Distinct()
				.ToList();
		}

		private static int SelectHighestLevelMonsterId(IEnumerable<int> monsterIds)
		{
			return (monsterIds ?? Enumerable.Empty<int>())
				.Where(id => id > 0)
				.Distinct()
				.OrderByDescending(id => MonsterManager.Instance.GetTemplate(id)?.Grades?.Max(grade => grade.Level) ?? 0)
				.ThenBy(id => id)
				.FirstOrDefault();
		}

		internal static int AdjustBatchCraftQuantity(int baseQuantity, double complexity)
		{
			var safeComplexity = Math.Max(1.0, complexity);
			return Math.Max(2, (int)Math.Round(Math.Max(1, baseQuantity) / safeComplexity));
		}

		private static BountyBoardMode GetBoardModeForCycleCategory(BountyCycleCategory category)
		{
			switch (category)
			{
			case BountyCycleCategory.Gathering:
				return BountyBoardMode.Gathering;
			case BountyCycleCategory.Crafting:
				return BountyBoardMode.Crafting;
			case BountyCycleCategory.War:
				return BountyBoardMode.PvP;
			default:
				return BountyBoardMode.Hunting;
			}
		}


        private bool TryReplaceWithMilestoneOffer(Character character, BountySlotRecord completedContract)
        {
            if (character == null || completedContract == null)
                return false;

            // Check type-specific milestone first
            switch (completedContract.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                    if (TryReplaceWithHarvestMilestone(character, completedContract))
                        return true;
                    break;
                case BountyObjectiveType.CraftItems:
                    if (TryReplaceWithCraftMilestone(character, completedContract))
                        return true;
                    break;
            }

            if (!CanOfferZoneMilestoneForBoard(completedContract))
                return false;

            // Zone milestone belongs only to the hunting board.
            return TryReplaceWithZoneMilestoneOffer(character, completedContract);
        }

        /// <summary>
        /// <summary>
        /// Harvest milestone — « Le filon mère » : every 10 harvest contracts completed,
        /// generates a multi-resource contract with rarity rolled from reputation rank
        /// and quantities boosted by a milestone multiplier.
        ///
        /// Formula: quantity = rarity budget × milestoneMultiplier(rarity)
        ///   Rare:      2 resources × 90-110
        ///   Epic:      3 resources × 200-250
        ///   Legendary: 4 resources × 260-300
        /// </summary>
        private bool TryReplaceWithHarvestMilestone(Character character, BountySlotRecord completedContract)
        {
            var areaId = GetAreaIdFromSubArea(completedContract.SubAreaId);
            if (areaId <= 0)
                return false;

            var completedHarvestInZone = BountyContractCompletionService.CountByAreaAndType(
                character.Id, areaId, (int)BountyObjectiveType.HarvestItems);
            if (!IsHarvestMilestoneCompletionCount(completedHarvestInZone))
                return false;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(completedContract.SubAreaId, character);
            var harvestTargets = character != null
                ? GetHarvestableTargetsForCharacter(character, completedContract.SubAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(completedContract.SubAreaId);

            // Roll rarity from reputation rank (Rare minimum for milestone)
            var reputationRank = BountyReputationService.GetRank(character.Id, areaId);
            var rarity = BountyReputationService.RollRarity(Rng, reputationRank);
            if (rarity < BountyRarity.Rare)
                rarity = BountyRarity.Rare;

            // Resource count and milestone multiplier by rarity
            var resourceCount = GetHarvestMilestoneResourceCount(rarity);
            var multiplier = GetHarvestMilestoneMultiplier(rarity);

            var targetIds = SelectGatheringTargetIds(harvestTargets, resourceCount, excludedResourceIds: null, excludedJobIds: null, Rng);
            if (targetIds.Count < 2)
            {
                Logger.Warn("[BountySlotManager] Harvest milestone for Character {0} in Area {1}, but not enough resource types available (need {2}, got {3})",
                    character.Name, areaId, resourceCount, targetIds.Count);
                return false;
            }

            var targetsByItemId = harvestTargets
                .GroupBy(target => target.ItemId)
                .ToDictionary(group => group.Key, group => group.First());
            var targets = targetIds
                .Select(targetId =>
                {
                    var baseQty = RollGatheringCount(rarity, character,
                        GetHarvestableTarget(targetsByItemId, targetId), targetIds.Count);
                    return new BountyTarget(targetId, (int)Math.Ceiling(baseQty * multiplier));
                })
                .ToList();
            var displayName = BuildContractTitle(BountyObjectiveType.HarvestItems, rarity,
                GetBountyZoneScopeLabel(completedContract.SubAreaId));

            var milestoneSlot = new BountySlotRecord
            {
                CharacterId = character.Id,
                SubAreaId = completedContract.SubAreaId,
                Slot = completedContract.Slot,
                ObjectiveType = (int)BountyObjectiveType.HarvestItems,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = "★ Filon mère " + displayName,
                Targets = targets
            };

            milestoneSlot.BoardMode = completedContract.BoardMode;
            ApplySlotData(completedContract, milestoneSlot);
            ExecuteDb(() => Database.Update(completedContract));
            InvalidateCache(character.Id, completedContract.SubAreaId);

            Logger.Info("[BountySlotManager] Harvest milestone « Filon mère » ({0}) created for Character {1} in Area {2}: {3} resources (×{4}, count={5})",
                rarity, character.Name, areaId, targetIds.Count, multiplier, completedHarvestInZone);

            return true;
        }

        private static int GetHarvestMilestoneResourceCount(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary: return 4;
                case BountyRarity.Epic: return 3;
                default: return 2; // Rare minimum
            }
        }

        private static float GetHarvestMilestoneMultiplier(BountyRarity rarity)
        {
            return 1f;
        }

        /// <summary>
        /// Craft milestone — « Commande de maître » : every 10 craft contracts completed,
        /// generates a multi-job craft contract with rarity rolled from reputation rank.
        /// Legendary offers prefer one complete, zone-appropriate set that the character can craft.
        /// Every piece in that set is requested once; the multi-job offer remains the fallback.
        ///
        /// Fallback quantity = RollCraftingCount(rarity) / complexityScore(recipe), clamped [2, 20]
        /// Complexity = 1 + (ingredients-2)*0.3 + subRecipes*0.5 + avgIngredientLevel/50
        ///   — simple items (pain, potion): ~10-15 units
        ///   — complex items (amulette, épée): ~3-5 units
        /// </summary>
        private bool TryReplaceWithCraftMilestone(Character character, BountySlotRecord completedContract)
        {
            var areaId = GetAreaIdFromSubArea(completedContract.SubAreaId);
            if (areaId <= 0)
                return false;

            var completedCraftInZone = BountyContractCompletionService.CountByAreaAndType(
                character.Id, areaId, (int)BountyObjectiveType.CraftItems);
            if (!IsCraftMilestoneCompletionCount(completedCraftInZone))
                return false;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(completedContract.SubAreaId, character);
            var items = character != null
                ? GetCraftableItemsForCharacter(character, completedContract.SubAreaId)
                : BountyZoneItemsResolver.Instance.GetBountyCraftableItems(completedContract.SubAreaId);

            if (items.Count < 2)
            {
                Logger.Warn("[BountySlotManager] Craft milestone for Character {0} in Area {1}, but not enough craftable items available",
                    character.Name, areaId);
                return false;
            }

            // Roll rarity from reputation rank (Rare minimum for milestone)
            var reputationRank = BountyReputationService.GetRank(character.Id, areaId);
            var rarity = BountyReputationService.RollRarity(Rng, reputationRank);
            if (rarity < BountyRarity.Rare)
                rarity = BountyRarity.Rare;

            var zoneLevel = ResolveBountyZoneLevel(completedContract.SubAreaId, scopeSubAreaId);
            var candidates = character != null
                ? BuildCraftTargetCandidates(character, items)
                : BuildBountyCraftTargetCandidates(items, zoneLevel);

            var selectedSet = rarity == BountyRarity.Legendary
                ? SelectLegendaryCraftMilestoneSet(BuildCompleteCraftMilestoneSets(candidates), zoneLevel, Rng)
                : default(CraftMilestoneSetCandidate);
            var selectedTargets = selectedSet.ItemSetId > 0
                ? selectedSet.Targets
                : SelectMultiJobCraftTargets(candidates, zoneLevel, GetCraftMilestoneItemCount(rarity), Rng);
            if (selectedTargets.Count < 2)
            {
                Logger.Warn("[BountySlotManager] Craft milestone for Character {0} in Area {1}, could not select enough targets",
                    character.Name, areaId);
                return false;
            }

            var targets = selectedTargets.Select(t =>
            {
                var qty = CraftSupplyCatalog.Quantity(character, t.ItemId, selectedSet.ItemSetId > 0 ? 1 : GetCraftMilestoneQuantity(rarity, t));
                return new BountyTarget(t.ItemId, qty);
            }).ToList();

            var totalUnits = targets.Sum(t => t.TargetCount);
            var displayName = BuildContractTitle(BountyObjectiveType.CraftItems, rarity,
                GetBountyZoneScopeLabel(completedContract.SubAreaId));
            if (selectedSet.ItemSetId > 0 && !string.IsNullOrWhiteSpace(selectedSet.Name))
                displayName += " - " + selectedSet.Name;

            var milestoneSlot = new BountySlotRecord
            {
                CharacterId = character.Id,
                SubAreaId = completedContract.SubAreaId,
                Slot = completedContract.Slot,
                ObjectiveType = (int)BountyObjectiveType.CraftItems,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = expiresAt,
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = "★ Commande de maître " + displayName,
                Targets = targets
            };

            milestoneSlot.BoardMode = completedContract.BoardMode;
            ApplySlotData(completedContract, milestoneSlot);
            ExecuteDb(() => Database.Update(completedContract));
            InvalidateCache(character.Id, completedContract.SubAreaId);

            Logger.Info("[BountySlotManager] Craft milestone « Commande de maître » ({0}) created for Character {1} in Area {2}: {3} items from {4} jobs, total {5} units (count={6})",
                rarity, character.Name, areaId, selectedTargets.Count, selectedTargets.Select(t => t.JobId).Distinct().Count(), totalUnits, completedCraftInZone);

            return true;
        }

        private static int GetCraftMilestoneItemCount(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary: return 4;
                case BountyRarity.Epic: return 3;
                default: return 2; // Rare minimum
            }
        }

        private static float GetCraftMilestoneMultiplier(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary: return 5f;
                case BountyRarity.Epic: return 3f;
                default: return 2.5f; // Rare
            }
        }

        /// <summary>
        /// Computes a craft complexity score for a recipe.
        /// Higher score = more complex recipe = fewer units should be required.
        ///
        /// Factors: ingredient count, sub-recipes (ingredients that are themselves crafted),
        /// and average ingredient level.
        ///
        /// Base score = 1.0
        /// + (ingredientCount - 2) × 0.3  (min 0)
        /// + subRecipeCount × 0.5
        /// + avgIngredientLevel / 50
        /// </summary>
        private static double GetCraftComplexityScore(RecipeRecord recipe)
        {
            if (recipe == null || recipe.IngredientIds == null || recipe.IngredientIds.Length == 0)
                return 1.0;

            var ingredientCount = recipe.IngredientIds.Length;
            var subRecipeCount = 0;
            var totalIngredientLevel = 0;
            var validIngredients = 0;

            foreach (var ingredientId in recipe.IngredientIds)
            {
                // Check if this ingredient is itself a crafted item (has a recipe)
                if (JobManager.Instance.Recipes.ContainsKey(ingredientId))
                    subRecipeCount++;

                // Look up ingredient template for level
                var ingredientTemplate = ItemManager.Instance.TryGetTemplate(ingredientId);
                if (ingredientTemplate != null)
                {
                    totalIngredientLevel += (int)ingredientTemplate.Level;
                    validIngredients++;
                }
            }

            var avgIngredientLevel = validIngredients > 0 ? (double)totalIngredientLevel / validIngredients : 0;
            var extraIngredients = Math.Max(0, ingredientCount - 2);

            return 1.0 + (extraIngredients * 0.3) + (subRecipeCount * 0.5) + (avgIngredientLevel / 50.0);
        }

        /// <summary>
        /// Computes the per-item craft quantity for a milestone contract.
        /// Base quantity = RollCraftingCount(rarity), scaled inversely by complexity.
        /// Clamped between [2, 20].
        /// </summary>
        private int GetCraftMilestoneQuantity(BountyRarity rarity, CraftTargetCandidate candidate)
        {
            var baseQty = RollCraftingCount(rarity);
            var complexity = 1.0;

            if (JobManager.Instance.Recipes.TryGetValue(candidate.ItemId, out var recipe))
            {
                complexity = GetCraftComplexityScore(recipe);
            }

            var quantity = (int)Math.Round(baseQty / complexity);
            quantity = Math.Max(2, Math.Min(20, quantity));

            Logger.Debug("[BountySlotManager] Craft milestone quantity: itemId={0}, base={1}, complexity={2:F2}, qty={3}",
                candidate.ItemId, baseQty, complexity, quantity);

            return quantity;
        }

        /// <summary>
        /// Select craft targets from different jobs for multi-job contracts.
        /// </summary>
        private List<CraftTargetCandidate> SelectMultiJobCraftTargets(
            IEnumerable<CraftTargetCandidate> candidates, int zoneLevel, int targetCount, Random rng)
        {
            if (candidates == null)
                return new List<CraftTargetCandidate>();

            var eligible = FilterCraftCandidatesForZone(candidates, zoneLevel, targetCount)
                .Where(c => c.JobId > 0)
                .GroupBy(c => c.JobId)
                .Select(g => g.OrderBy(c => Math.Abs(c.ResultLevel - zoneLevel)).First())
                .ToList();

            if (eligible.Count == 0)
                return new List<CraftTargetCandidate>();

            var shuffled = eligible.OrderBy(_ => rng.Next()).ToList();
            var selected = new List<CraftTargetCandidate>();
            var usedJobs = new HashSet<int>();

            foreach (var candidate in shuffled)
            {
                if (usedJobs.Add(candidate.JobId))
                {
                    selected.Add(candidate);
                    if (selected.Count >= targetCount)
                        break;
                }
            }

            return selected;
        }

        private bool TryReplaceWithZoneMilestoneOffer(Character character, BountySlotRecord completedContract)
        {
            if (character == null || completedContract == null)
                return false;

            var areaId = GetAreaIdFromSubArea(completedContract.SubAreaId);
            if (areaId <= 0)
                return false;

            var completedInZone = BountyContractCompletionService.CountByArea(character.Id, areaId);
            if (!IsZoneMilestoneCompletionCount(completedInZone))
                return false;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            var scopeSubAreaId = ResolveBountyPoolSubAreaId(completedContract.SubAreaId, character);
            var hasDungeon = HasDungeonInZone(completedContract.SubAreaId, scopeSubAreaId);

            if (hasDungeon)
            {
                // Zone has a dungeon: generate Legendary Dungeon contract
                var milestoneSlot = GenerateZoneMilestoneSlot(character.Id, completedContract.SubAreaId,
                    completedContract.Slot, expiresAt);

                if (milestoneSlot == null)
                {
                    Logger.Warn("[BountySlotManager] Zone milestone reached for Character {0} in Area {1}, but no Legendary dungeon offer could be generated",
                        character.Name, areaId);
                    return false;
                }

                milestoneSlot.BoardMode = completedContract.BoardMode;
                ApplySlotData(completedContract, milestoneSlot);
                ExecuteDb(() => Database.Update(completedContract));
                InvalidateCache(character.Id, completedContract.SubAreaId);

                Logger.Info("[BountySlotManager] Zone milestone dungeon offer created for Character {0} in Area {1}: {2} (count={3})",
                    character.Name, areaId, completedContract.DisplayName, completedInZone);
            }
            else
            {
                // No dungeon in zone: generate 2 Legendary Monster (chasse) contracts
                var monsters = GetMonstersInZone(completedContract.SubAreaId, scopeSubAreaId);
                if (monsters.Count == 0)
                {
                    Logger.Warn("[BountySlotManager] Zone milestone reached for Character {0} in Area {1}, but no monsters available for Legendary contracts",
                        character.Name, areaId);
                    return false;
                }

                // Slot #1: replace the completed contract with a Legendary monster contract
                var slot1 = CreateSlotForObjective(BountyObjectiveType.DefeatMonsters, character.Id,
                    completedContract.SubAreaId, completedContract.Slot, monsters,
                    BountyRarity.Legendary, expiresAt, scopeSubAreaId: scopeSubAreaId);
                if (slot1 == null)
                {
                    Logger.Warn("[BountySlotManager] Zone milestone: failed to generate first Legendary monster slot for Character {0}",
                        character.Name);
                    return false;
                }
                slot1.BoardMode = completedContract.BoardMode;
                ApplySlotData(completedContract, slot1);
                ExecuteDb(() => Database.Update(completedContract));

                // Slot #2: find an available slot and fill it with a second Legendary monster contract
                var allSlots = LoadOrCreateSlots(character, completedContract.SubAreaId);
                var freeSlot = allSlots.FirstOrDefault(s =>
                    s.Status == BountySlotStatus.Available && s.Slot != completedContract.Slot);
                if (freeSlot != null)
                {
                    var excludedMonsterIds = new HashSet<int>(slot1.Targets?.Select(t => t.MonsterId) ?? Enumerable.Empty<int>());
                    var slot2 = CreateSlotForObjective(BountyObjectiveType.DefeatMonsters, character.Id,
                        completedContract.SubAreaId, freeSlot.Slot, monsters,
                        BountyRarity.Legendary, expiresAt, scopeSubAreaId: scopeSubAreaId,
                        excludedMonsterIds: excludedMonsterIds);
                    if (slot2 != null)
                    {
                        slot2.BoardMode = freeSlot.BoardMode;
                        ApplySlotData(freeSlot, slot2);
                        ExecuteDb(() => Database.Update(freeSlot));
                        Logger.Info("[BountySlotManager] Zone milestone: second Legendary monster contract added to slot {0} for Character {1}",
                            freeSlot.Slot, character.Name);
                    }
                }

                InvalidateCache(character.Id, completedContract.SubAreaId);

                Logger.Info("[BountySlotManager] Zone milestone: 2 Legendary monster (chasse) contracts created for Character {0} in Area {1} (count={2})",
                    character.Name, areaId, completedInZone);
            }

            return true;
        }

        /// <summary>
        /// Check if all contracts are done and refresh the zone
        /// </summary>
        private void CheckAndRefreshZone(Character character, int subAreaId)
        {
            // A milestone replaces a just-completed slot in the database. Do not
            // reuse the board cached before that replacement, otherwise a later
            // completion can regenerate the old completed slot over the milestone.
            InvalidateCache(character.Id, subAreaId);
            var slots = LoadOrCreateSlots(character, subAreaId);
            var completedCount = slots.Count(s => s.Status == BountySlotStatus.Completed);
            var reputationRank = BountyReputationService.GetRank(character, subAreaId);
            var refreshThreshold = BountyReputationService.GetBoardSlotCount(reputationRank);

            if (HasCompletedBoard(completedCount, reputationRank))
            {
                Logger.Info("[BountySlotManager] All {0} contracts completed for Character {1} in SubArea {2}, refreshing...",
                    refreshThreshold, character.Name, subAreaId);

                // IMPORTANT: Create a copy to avoid "collection was modified" error
                var completedSlots = slots.Where(s => s.Status == BountySlotStatus.Completed).ToList();
                var scopeSubAreaId = ResolveBountyPoolSubAreaId(subAreaId, character);
                var monsters = GetMonstersInZone(subAreaId, scopeSubAreaId);
                var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);

                // Regenerate in place so the unique CharacterId/SubAreaId/Slot key remains valid.
                foreach (var slot in completedSlots)
                    RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);

                InvalidateCache(character.Id, subAreaId);
                SaveLastBoardSnapshot(character.Id, subAreaId, LoadOrCreateSlots(character, subAreaId));
            }
        }

        /// <summary>
        /// Abandon a contract (reset to available with new target)
        /// </summary>
        public bool AbandonContract(Character character, int slotId)
        {
            var slot = ExecuteDb(() => Database.Query<BountySlotRecord>($"SELECT * FROM bounty_slots WHERE Id = {slotId}").FirstOrDefault());

            if (slot == null || slot.CharacterId != character.Id)
                return false;

            if (slot.Status != BountySlotStatus.Active &&
                !(slot.IsHuntingSeries && slot.Status == BountySlotStatus.Available))
                return false;

            if (!CanAbandon(character, slot.SubAreaId))
            {
                character.SendServerMessage(
                    "Vous avez deja utilise votre abandon pour ce cycle. Terminez cinq primes dans cette zone pour en recuperer un autre.",
                    System.Drawing.Color.Goldenrod);
                return false;
            }

            if (slot.IsHuntingSeriesFinal)
            {
                var reset = ResetHuntingSeries(character, slot.SubAreaId);
                if (reset)
                    TryRecordAbandonment(character, slot.SubAreaId);
                return reset;
            }

            if (slot.IsHuntingSeries)
            {
                var replaced = ReplaceHuntingSeriesContract(character, slot);
                if (replaced)
                    TryRecordAbandonment(character, slot.SubAreaId);
                return replaced;
            }

            if (!TryResolveRegenerationPool(character, slot, out var scopeSubAreaId, out var poolScope, out var monsters) ||
                monsters.Count == 0)
                return false;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            BountyQuestBridge.ReleaseSessionIds(character.Client, slot);

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
            {
                BountyPvpTargetManager.DespawnTarget(slot);
            }

            RegenerateSlot(slot, monsters, expiresAt, poolScope);
            TryRecordAbandonment(character, slot.SubAreaId);
            InvalidateCache(character.Id, slot.SubAreaId);

            Logger.Info("[BountySlotManager] Character {0} abandoned bounty contract, new contract generated",
                character.Name);

            BountyReputationService.SendCurrentZoneUiOverlay(character);
            return true;
        }

        public int AbandonAllActiveContracts(Character character)
        {
            if (character == null)
                return 0;

            var activeContracts = GetActiveContracts(character);
            var currentSubAreaId = character.Map?.SubArea?.Id ?? 0;
            var currentZoneSubAreaId = currentSubAreaId > 0
                ? ResolveBoardZoneSubAreaId(currentSubAreaId)
                : 0;
            var currentSeriesSlots = currentZoneSubAreaId > 0
                ? LoadSlotsFromDb(character.Id, currentZoneSubAreaId, BountyBoardMode.Hunting)
                    .Where(slot => slot != null && slot.IsHuntingSeries)
                    .ToList()
                : new List<BountySlotRecord>();

            if (activeContracts.Count == 0 && currentSeriesSlots.Count == 0)
                return 0;

            var abandoned = 0;
            var huntingSeriesSlots = activeContracts
                .Where(slot => slot.IsHuntingSeries &&
                    (currentZoneSubAreaId <= 0 ||
                     ResolveBoardZoneSubAreaId(slot.SubAreaId) == currentZoneSubAreaId))
                .Concat(currentSeriesSlots)
                .GroupBy(slot => slot.Id)
                .Select(group => group.First())
                .ToList();
            var huntingGroups = huntingSeriesSlots
                .GroupBy(slot => ResolveBoardZoneSubAreaId(slot.SubAreaId))
                .ToList();
            foreach (var group in huntingGroups)
            {
                if (!CanAbandon(character, group.Key))
                    continue;

                if (ResetHuntingSeries(character, group.Key))
                {
                    TryRecordAbandonment(character, group.Key);
                    abandoned += group.Count();
                }
            }

            foreach (var slot in activeContracts.Where(slot => !slot.IsHuntingSeries))
            {
                if (TryAbandonActiveSlot(character, slot))
                    abandoned++;
            }

            return abandoned;
        }

        private bool TryAbandonActiveSlot(Character character, BountySlotRecord slot)
        {
            if (character == null || slot == null)
                return false;

            if (slot.CharacterId != character.Id || slot.Status != BountySlotStatus.Active)
                return false;

            if (slot.IsHuntingSeries)
                return false;

            if (!CanAbandon(character, slot.SubAreaId))
                return false;

            if (!TryResolveRegenerationPool(character, slot, out _, out var scopeSubAreaId, out var monsters) ||
                monsters.Count == 0)
                return false;

            var expiresAt = DateTime.UtcNow.AddHours(CONTRACT_DURATION_HOURS);
            BountyQuestBridge.ReleaseSessionIds(character.Client, slot);

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
            {
                BountyPvpTargetManager.DespawnTarget(slot);
            }

            RegenerateSlot(slot, monsters, expiresAt, scopeSubAreaId);
            TryRecordAbandonment(character, slot.SubAreaId);
            InvalidateCache(character.Id, slot.SubAreaId);
            return true;
        }

        internal bool PersistTurnInAtomic(Character character, BountySlotRecord slot)
        {
            if (character == null || slot == null)
                return false;

            try
            {
                ExecuteDb(() =>
                {
                    using (var transaction = Database.GetTransaction())
                    {
                        // RemoveItem only mutates the live inventory and queues
                        // the delete. Save it in the same transaction as the
                        // bounty row so a failed bounty update cannot commit a
                        // partial deposit.
                        character.Inventory.Save(Database, false);
                        Database.Update(slot);
                        transaction.Complete();
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountySlotManager] Atomic bounty turn-in failed for slot {0}", slot.Id);
                return false;
            }
        }

        internal void UpdateSlotRecord(BountySlotRecord slot)
        {
            if (slot == null)
                return;

            ExecuteDb(() => Database.Update(slot));
        }

        private void ExecuteDb(Action action)
        {
            ExecuteDb(() =>
            {
                action();
                return true;
            });
        }

        private T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            using (var wait = new ManualResetEvent(false))
            {
                T result = default(T);
                Exception exception = null;

                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                    }
                    finally
                    {
                        wait.Set();
                    }
                });

                wait.WaitOne();

                if (exception != null)
                    ExceptionDispatchInfo.Capture(exception).Throw();

                return result;
            }
        }

        /// <summary>
        /// Invalidate cache for a character/zone
        /// </summary>
        private void InvalidateCache(int characterId, int subAreaId)
        {
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            var prefix = characterId + ":" + zoneSubAreaId + ":";
            var keys = _characterSlots.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (var key in keys)
                _characterSlots.Remove(key);
        }

        public void DropCachedSlots(int characterId)
        {
            InvalidateCacheForCharacter(characterId);
        }

        private void InvalidateCacheForCharacter(int characterId)
        {
            var prefix = characterId + ":";
            var keys = _characterSlots.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (var key in keys)
                _characterSlots.Remove(key);
        }

        private string GetCacheKey(int characterId, int subAreaId, BountyBoardMode? boardMode = null)
        {
            var zoneSubAreaId = ResolveBountyZoneSubAreaId(subAreaId);
            return characterId + ":" + zoneSubAreaId + ":" + GetBoardModeKey(boardMode);
        }

        private static string GetBoardModeKey(BountyBoardMode? boardMode)
        {
            return boardMode.HasValue ? boardMode.Value.ToString().ToUpperInvariant() : "LEGACY";
        }

        private static string BuildBoardModeWhereClause(BountyBoardMode? boardMode)
        {
            if (!boardMode.HasValue)
                return "1 = 1";

            if (boardMode.Value == BountyBoardMode.Mixed)
                return "(BoardMode = 'MIXED' OR BoardMode IS NULL OR BoardMode = '')";

            return "BoardMode = '" + boardMode.Value.ToString().ToUpperInvariant() + "'";
        }

        /// <summary>
        /// Cleanup expired slots (call periodically)
        /// </summary>
        public void CleanupExpiredSlots()
        {
            var expired = ExecuteDb(() => Database.Query<BountySlotRecord>(BountySlotRelator.FetchExpired).ToList());

            foreach (var slot in expired)
            {
                slot.Status = BountySlotStatus.Expired;
                ExecuteDb(() => Database.Update(slot));
            }

            if (expired.Count > 0)
            {
                Logger.Info("[BountySlotManager] Marked {0} expired bounty slots", expired.Count);
            }
        }
    }

    public struct BountyRefreshOfferPreview
    {
        public static readonly BountyRefreshOfferPreview Unavailable = new BountyRefreshOfferPreview(0, 1, 0, 0);

        public BountyRefreshOfferPreview(ulong cost, int zoneLevel, int refreshCountSinceReset, int refreshableOfferCount, int freeRefreshCredits = 0)
        {
            Cost = cost;
            ZoneLevel = zoneLevel;
            RefreshCountSinceReset = refreshCountSinceReset;
            RefreshableOfferCount = refreshableOfferCount;
            FreeRefreshCredits = Math.Max(0, freeRefreshCredits);
        }

        public ulong Cost { get; }
        public int ZoneLevel { get; }
        public int RefreshCountSinceReset { get; }
        public int RefreshableOfferCount { get; }
        public int FreeRefreshCredits { get; }
        public bool CanRefresh => RefreshableOfferCount > 0;
        public bool IsFree => Cost == 0;
    }

    public struct BountyRefreshResult
    {
        private BountyRefreshResult(bool success, string message, ulong cost, int zoneLevel, int refreshedOfferCount, int refreshCountSinceReset)
        {
            Success = success;
            Message = message;
            Cost = cost;
            ZoneLevel = zoneLevel;
            RefreshedOfferCount = refreshedOfferCount;
            RefreshCountSinceReset = refreshCountSinceReset;
        }

        public bool Success { get; }
        public string Message { get; }
        public ulong Cost { get; }
        public int ZoneLevel { get; }
        public int RefreshedOfferCount { get; }
        public int RefreshCountSinceReset { get; }

        public static BountyRefreshResult Successful(ulong cost, int zoneLevel, int refreshedOfferCount, int refreshCountSinceReset)
        {
            return new BountyRefreshResult(true, null, cost, zoneLevel, refreshedOfferCount, refreshCountSinceReset);
        }

        public static BountyRefreshResult Failed(string message, ulong cost = 0, int zoneLevel = 1, int refreshedOfferCount = 0)
        {
            return new BountyRefreshResult(false, message, cost, zoneLevel, refreshedOfferCount, 0);
        }
    }

    internal struct BountyRefreshCounters
    {
        public BountyRefreshCounters(int refreshCountSinceReset, int completedCountSinceReset, bool resetTriggered)
        {
            RefreshCountSinceReset = refreshCountSinceReset;
            CompletedCountSinceReset = completedCountSinceReset;
            ResetTriggered = resetTriggered;
        }

        public int RefreshCountSinceReset { get; }
        public int CompletedCountSinceReset { get; }
        public bool ResetTriggered { get; }
    }
}

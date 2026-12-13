using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.Threading;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Items.Player.Custom;
using Stump.Server.WorldServer.Game.Maps;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Manages loot tables for bounty treasure chests.
    /// Derives loot from monster drops in each zone or from custom bounty_loot_tables.
    /// </summary>
    public class BountyLootManager : DataManager<BountyLootManager>
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private const int LevelBracketSize = 20;

        // Cached monster drops per SubArea (computed from monsters_spawns + monsters_drops)
        private Dictionary<int, List<BountyLootEntry>> _zoneDropsCache;

        // Custom bounty loot entries from bounty_loot_tables
        private Dictionary<int, Dictionary<string, List<BountyLootEntry>>> _customLootTables;
        private Dictionary<int, int> _subAreaLevels;

        [Initialization(InitializationPass.Seventh)]
        public override void Initialize()
        {
            Logger.Info("[BountyLootManager] Initializing...");
            _zoneDropsCache = new Dictionary<int, List<BountyLootEntry>>();
            _customLootTables = new Dictionary<int, Dictionary<string, List<BountyLootEntry>>>();
            _subAreaLevels = Database.Query<SubAreaRecord>(SubAreaRecordRelator.FetchQuery)
                .ToDictionary(record => record.Id, record => Math.Max(1, (int)record.Level));

            LoadCustomLootTables();
            Logger.Info("[BountyLootManager] Initialized. Custom loot entries: {0} zones", _customLootTables.Count);
        }

        /// <summary>
        /// Load custom loot tables from bounty_loot_tables (if table exists)
        /// </summary>
        private void LoadCustomLootTables()
        {
            try
            {
                var records = Database.Query<BountyLootRecord>("SELECT * FROM bounty_loot_tables");
                foreach (var record in records)
                {
                    if (!_customLootTables.ContainsKey(record.SubAreaId))
                        _customLootTables[record.SubAreaId] = new Dictionary<string, List<BountyLootEntry>>();

                    if (!_customLootTables[record.SubAreaId].ContainsKey(record.Rarity))
                        _customLootTables[record.SubAreaId][record.Rarity] = new List<BountyLootEntry>();

                    _customLootTables[record.SubAreaId][record.Rarity].Add(new BountyLootEntry
                    {
                        ItemId = record.ItemId,
                        MinQuantity = record.MinQuantity,
                        MaxQuantity = record.MaxQuantity,
                        DropRate = record.DropRate
                    });
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("[BountyLootManager] Could not load bounty_loot_tables (table may not exist): " + ex.Message);
            }
        }

        /// <summary>
        /// Get loot entries from custom table for a specific zone/rarity
        /// </summary>
        public List<BountyLootEntry> GetLootForSubArea(int subAreaId, string rarity)
        {
            if (_customLootTables.TryGetValue(subAreaId, out var rarityDict))
            {
                if (rarityDict.TryGetValue(rarity, out var entries))
                    return entries;

                // Fallback to COMMON if specific rarity not found
                if (rarityDict.TryGetValue("COMMON", out entries))
                    return entries;
            }

            return null;
        }

        public List<BountyLootEntry> GetLootForArea(int areaId, string rarity)
        {
            var subAreaIds = GetSubAreaIdsForArea(areaId);
            if (subAreaIds.Count == 0)
                return null;

            var aggregatedEntries = new List<BountyLootEntry>();
            foreach (var subAreaId in subAreaIds)
            {
                var entries = GetLootForSubArea(subAreaId, rarity);
                if (entries == null || entries.Count == 0)
                    continue;

                aggregatedEntries.AddRange(entries);
            }

            return MergeEntries(aggregatedEntries);
        }

        public List<BountyLootEntry> GetLootForLevelBracket(int zoneLevel, string rarity)
        {
            var bracketSubAreaIds = GetLevelBracketSubAreaIds(zoneLevel);
            if (bracketSubAreaIds.Count == 0)
                return null;

            var aggregatedEntries = new List<BountyLootEntry>();
            foreach (var subAreaId in bracketSubAreaIds)
            {
                var entries = GetLootForSubArea(subAreaId, rarity);
                if (entries == null || entries.Count == 0)
                    continue;

                aggregatedEntries.AddRange(entries);
            }

            return MergeEntries(aggregatedEntries);
        }

        /// <summary>
        /// Get monster drops for a SubArea by aggregating all monster spawns in that zone
        /// </summary>
        public List<BountyLootEntry> GetMonsterDropsForSubArea(int subAreaId)
        {
            if (_zoneDropsCache.TryGetValue(subAreaId, out var cached))
                return cached;

            var entries = new List<BountyLootEntry>();

            try
            {
                // Get all monster spawns in this SubArea
                var spawns = MonsterManager.Instance.GetMonsterSpawns()
                    .Where(s => s.SubAreaId == subAreaId && !s.IsDisabled)
                    .Select(s => s.MonsterId)
                    .Distinct()
                    .ToList();

                // Aggregate drops from all monsters
                foreach (var monsterId in spawns)
                {
                    var template = MonsterManager.Instance.GetTemplate(monsterId);
                    if (template == null) continue;

                    foreach (var drop in template.DroppableItems)
                    {
                        // Only include items with reasonable drop rate
                        if (drop.DropRateForGrade3 <= 0) continue;

                        // Familiers/montiliers : drops de combat exclusifs, jamais dans les trésors de bounty
                        if (PetManager.Instance.GetPetTemplate(drop.ItemId) != null) continue;

                        entries.Add(new BountyLootEntry
                        {
                            ItemId = drop.ItemId,
                            MinQuantity = 1,
                            MaxQuantity = Math.Max(1, drop.DropLimit > 0 ? drop.DropLimit : 3),
                            DropRate = (float)drop.DropRateForGrade3
                        });
                    }
                }

                // Remove duplicates (keep highest drop rate)
                entries = entries
                    .GroupBy(e => e.ItemId)
                    .Select(g => g.OrderByDescending(e => e.DropRate).First())
                    .ToList();

                _zoneDropsCache[subAreaId] = entries;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyLootManager] Error computing drops for SubArea " + subAreaId);
            }

            return entries;
        }

        public List<BountyLootEntry> GetMonsterDropsForArea(int areaId)
        {
            var subAreaIds = GetSubAreaIdsForArea(areaId);
            if (subAreaIds.Count == 0)
                return new List<BountyLootEntry>();

            var aggregatedEntries = new List<BountyLootEntry>();
            foreach (var subAreaId in subAreaIds)
            {
                var entries = GetMonsterDropsForSubArea(subAreaId);
                if (entries == null || entries.Count == 0)
                    continue;

                aggregatedEntries.AddRange(entries);
            }

            return MergeEntries(aggregatedEntries) ?? new List<BountyLootEntry>();
        }

        public int GetAreaLevel(int areaId, int fallbackSubAreaId = 0)
        {
            var subAreaIds = GetSubAreaIdsForArea(areaId);
            if (subAreaIds.Count > 0)
            {
                var levels = subAreaIds
                    .Where(id => _subAreaLevels.ContainsKey(id))
                    .Select(id => Math.Max(1, _subAreaLevels[id]))
                    .ToList();

                if (levels.Count > 0)
                    return Math.Max(1, (int)Math.Round(levels.Average()));
            }

            if (fallbackSubAreaId > 0 && _subAreaLevels.TryGetValue(fallbackSubAreaId, out var fallbackLevel))
                return Math.Max(1, fallbackLevel);

            return 1;
        }

        public List<BountyLootEntry> GetMonsterDropsForLevelBracket(int zoneLevel)
        {
            var bracketSubAreaIds = GetLevelBracketSubAreaIds(zoneLevel);
            if (bracketSubAreaIds.Count == 0)
                return new List<BountyLootEntry>();

            var aggregatedEntries = new List<BountyLootEntry>();
            foreach (var subAreaId in bracketSubAreaIds)
            {
                var entries = GetMonsterDropsForSubArea(subAreaId);
                if (entries == null || entries.Count == 0)
                    continue;

                aggregatedEntries.AddRange(entries);
            }

            return MergeEntries(aggregatedEntries);
        }

        public List<BountyLootEntry> GetMonsterDropsForMonsters(IEnumerable<int> monsterIds)
        {
            var entries = new List<BountyLootEntry>();
            if (monsterIds == null)
            {
                return entries;
            }

            foreach (var monsterId in monsterIds.Distinct())
            {
                var template = MonsterManager.Instance.GetTemplate(monsterId);
                if (template == null) continue;

                foreach (var drop in template.DroppableItems)
                {
                    if (drop.DropRateForGrade3 <= 0) continue;

                    // Familiers/montiliers : drops de combat exclusifs, jamais dans les trésors de bounty
                    if (PetManager.Instance.GetPetTemplate(drop.ItemId) != null) continue;

                    entries.Add(new BountyLootEntry
                    {
                        ItemId = drop.ItemId,
                        MinQuantity = 1,
                        MaxQuantity = Math.Max(1, drop.DropLimit > 0 ? drop.DropLimit : 3),
                        DropRate = (float)drop.DropRateForGrade3
                    });
                }
            }

            return entries
                .GroupBy(e => e.ItemId)
                .Select(g => g.OrderByDescending(e => e.DropRate).First())
                .ToList();
        }

        private List<int> GetLevelBracketSubAreaIds(int zoneLevel)
        {
            var safeLevel = Math.Max(1, zoneLevel);
            var bracketMin = ((safeLevel - 1) / LevelBracketSize) * LevelBracketSize + 1;
            var bracketMax = bracketMin + LevelBracketSize - 1;

            return _subAreaLevels
                .Where(entry => entry.Value >= bracketMin && entry.Value <= bracketMax)
                .Select(entry => entry.Key)
                .ToList();
        }

        private List<int> GetSubAreaIdsForArea(int areaId)
        {
            var area = World.Instance.GetArea(areaId);
            return area?.SubAreas
                .Select(subArea => subArea.Id)
                .Distinct()
                .ToList() ?? new List<int>();
        }

        private static List<BountyLootEntry> MergeEntries(IEnumerable<BountyLootEntry> entries)
        {
            if (entries == null)
                return null;

            var mergedEntries = entries
                .GroupBy(entry => entry.ItemId)
                .Select(group => new BountyLootEntry
                {
                    ItemId = group.Key,
                    MinQuantity = group.Min(entry => entry.MinQuantity),
                    MaxQuantity = group.Max(entry => entry.MaxQuantity),
                    DropRate = group.Max(entry => entry.DropRate)
                })
                .ToList();

            return mergedEntries.Count > 0 ? mergedEntries : null;
        }

        /// <summary>
        /// Clear cache (useful after DB updates)
        /// </summary>
        public void InvalidateCache()
        {
            _zoneDropsCache.Clear();
            _customLootTables.Clear();
            LoadCustomLootTables();
        }
    }

    /// <summary>
    /// Represents a single loot entry for bounty rewards
    /// </summary>
    public class BountyLootEntry
    {
        public int ItemId { get; set; }
        public int MinQuantity { get; set; } = 1;
        public int MaxQuantity { get; set; } = 3;
        public float DropRate { get; set; } = 0.1f;
    }

    /// <summary>
    /// ORM record for bounty_loot_tables
    /// </summary>
    [Stump.ORM.SubSonic.SQLGeneration.Schema.TableName("bounty_loot_tables")]
    public class BountyLootRecord : Stump.ORM.IAutoGeneratedRecord
    {
        public int Id { get; set; }
        public int SubAreaId { get; set; }
        public int ItemId { get; set; }
        public float DropRate { get; set; }
        public int MinQuantity { get; set; }
        public int MaxQuantity { get; set; }
        public string Rarity { get; set; }
    }
}

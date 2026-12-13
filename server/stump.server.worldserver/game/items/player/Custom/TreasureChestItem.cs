using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using NLog;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Maps;

namespace Stump.Server.WorldServer.Game.Items.Player.Custom
{
    /// <summary>
    /// Treasure chest items given as bounty/contract rewards.
    /// When used, gives random kamas + zone resources based on rarity.
    /// IDs 31701-31704 (must be < 32768 for signed VarShort protocol encoding).
    /// </summary>
    [ItemId(ItemIdEnum.TRESOR_POUSSIEREUX)]    // Common
    [ItemId(ItemIdEnum.TRESOR_MODESTE)]        // Rare
    [ItemId(ItemIdEnum.TRESOR_RADIEUX)]        // Epic
    [ItemId(ItemIdEnum.TRESOR_LEGENDAIRE)]     // Legendary
    public class TreasureChestItem : BasePlayerItem
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random Rng = new Random();

        // Kamas ranges per treasure tier (base values, scaled by zone level)
        private static readonly Dictionary<int, (int min, int max, double multiplier)> TreasureKamasConfig = new Dictionary<int, (int min, int max, double multiplier)>
        {
            { 31701, (400, 1500, 1.25) },    // Trésor Poussiéreux (Common)
            { 31702, (1200, 4000, 2.0) },   // Trésor Modeste (Rare)
            { 31703, (2000, 8000, 4.0) },    // Trésor Radieux (Epic)
            { 31704, (8000, 30000, 5.0) },   // Trésor Légendaire (Legendary)
        };

        // Number of resource drops per tier
        private static readonly Dictionary<int, (int min, int max)> TreasureDropCount = new Dictionary<int, (int min, int max)>
        {
            { 31701, (2, 3) },   // Common
            { 31702, (3, 5) },   // Rare
            { 31703, (3, 6) },   // Epic
            { 31704, (5, 10) },  // Legendary
        };

        public TreasureChestItem(Character owner, PlayerItemRecord record)
            : base(owner, record)
        {
        }

        public override uint UseItem(int amount = 1, Cell targetCell = null, Character target = null)
        {
            var itemId = (int)Template.Id;

            if (!TreasureKamasConfig.TryGetValue(itemId, out var kamasConfig))
            {
                Logger.Warn($"[TreasureChestItem] Unknown treasure item ID: {itemId}");
                Owner.SendServerMessage("Ce coffre ne peut pas etre ouvert.", Color.Red);
                return 0;
            }

            var requestedAmount = Math.Max(1, Math.Min(amount, (int)Stack));
            var consumed = 0;
            var remainingEffects = Effects;

            for (var i = 0; i < requestedAmount; i++)
            {
                OpenSingleTreasure(itemId, kamasConfig, remainingEffects);
                remainingEffects = BountyTreasureMetadata.RemoveFirstUnitEffects(remainingEffects, 1);
                consumed++;
            }

            if (consumed > 0 && consumed < Stack)
            {
                Effects = remainingEffects;
                OnObjectModified();
            }

            return (uint)consumed;
        }

        private void OpenSingleTreasure(int itemId, (int min, int max, double multiplier) kamasConfig, IEnumerable<EffectBase> effects)
        {
            var unitEffects = BountyTreasureMetadata.GetFirstUnitEffects(effects);
            var sourceSubAreaId = BountyTreasureMetadata.TryGetSubAreaId(unitEffects) ?? Owner.Map?.SubArea?.Id ?? 0;
            var sourceAreaId = BountyTreasureMetadata.TryGetAreaId(unitEffects);
            if (!sourceAreaId.HasValue && BountyTreasureMetadata.TryGetTargets(unitEffects).Count == 0)
                sourceAreaId = Owner.Map?.SubArea?.Area?.Id;
            var zoneLevel = ResolveTreasureZoneLevel(unitEffects, sourceAreaId, sourceSubAreaId);

            var levelMultiplier = 1.0 + (zoneLevel / 50.0);
            var baseKamas = Rng.Next(kamasConfig.min, kamasConfig.max + 1);
            var finalKamas = (ulong)(baseKamas * kamasConfig.multiplier * levelMultiplier);

            Owner.Inventory.AddKamas(finalKamas);
            Owner.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 45, finalKamas);

            Logger.Debug($"[TreasureChestItem] {Owner.Name} opened {Template.Name}: +{finalKamas} kamas (area {FormatAreaId(sourceAreaId)}, source subarea {sourceSubAreaId}, zone level {zoneLevel})");

            var dropCount = TreasureDropCount.TryGetValue(itemId, out var dropConfig)
                ? Rng.Next(dropConfig.min, dropConfig.max + 1)
                : 1;

            var droppedItems = GetZoneResourceDrops(sourceAreaId, sourceSubAreaId, zoneLevel, dropCount, itemId);

            foreach (var (resourceId, qty) in droppedItems)
            {
                var template = ItemManager.Instance.TryGetTemplate(resourceId);
                if (template == null)
                    continue;

                Owner.Inventory.AddItem(template, qty);
                Owner.SendInformationMessage(
                    TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE,
                    21,
                    qty,
                    template.Id);
                Logger.Debug($"[TreasureChestItem] {Owner.Name} received {qty}x {template.Name}");
            }
        }

        /// <summary>
        /// Get random resource drops based on zone and treasure tier.
        /// Equipment: chance starts at Modeste and scales upward, max 1 quantity.
        /// Resources: standard drop rate and quantities.
        /// </summary>
        private int ResolveTreasureZoneLevel(IEnumerable<EffectBase> effects, int? areaId, int subAreaId)
        {
            var metadataLevel = BountyTreasureMetadata.TryGetZoneLevel(effects);
            if (metadataLevel.HasValue)
                return Math.Max(1, metadataLevel.Value);

            if (areaId.HasValue)
                return BountyLootManager.Instance.GetAreaLevel(areaId.Value, subAreaId);

            var currentLevel = Owner.Map?.SubArea != null ? (int)Owner.Map.SubArea.Record.Level : 1;
            return Math.Max(1, currentLevel);
        }

        private List<(int itemId, int quantity)> GetZoneResourceDrops(int? areaId, int subAreaId, int zoneLevel, int count, int treasureId)
        {
            if (!areaId.HasValue && subAreaId <= 0)
            {
                return CreateFallbackDrops();
            }
            try
            {
                var lootEntries = ResolveLootEntries(areaId, subAreaId, zoneLevel, treasureId);
                if (lootEntries == null || lootEntries.Count == 0)
                {
                    return CreateFallbackDrops();
                }

                var results = new List<(int itemId, int quantity)>();
                if (GetGuaranteedEquipmentCount(treasureId) > 0)
                    AddGuaranteedEquipmentDrop(results, lootEntries, areaId, subAreaId, zoneLevel, treasureId);

                // Legendaire: 25% de chance d'un bonus (2eme equipement)
                var extraChance = GetExtraEquipmentChance(treasureId);
                if (extraChance > 0 && Rng.NextDouble() < extraChance)
                    AddGuaranteedEquipmentDrop(results, lootEntries, areaId, subAreaId, zoneLevel, treasureId);

                AddEquipmentChanceDrop(results, lootEntries, areaId, subAreaId, zoneLevel, treasureId);
                AddResourceDrops(results, lootEntries, count);
                AddCosmeticChanceDrop(results, lootEntries, treasureId);
                AddDofusBonusDrop(results, lootEntries, treasureId);

                return results.Count > 0 ? results : CreateFallbackDrops();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"[TreasureChestItem] Error getting loot for Area {FormatAreaId(areaId)} / SubArea {subAreaId}");
                return CreateFallbackDrops();
            }
        }

        private List<BountyLootEntry> ResolveLootEntries(int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            List<BountyLootEntry> lootEntries;
            if (areaId.HasValue)
            {
                lootEntries = FirstNonEmptyLoot(
                    BountyLootManager.Instance.GetLootForArea(areaId.Value, GetRarityFromTreasureId(treasureId)),
                    BountyLootManager.Instance.GetMonsterDropsForArea(areaId.Value),
                    BountyLootManager.Instance.GetLootForLevelBracket(zoneLevel, GetRarityFromTreasureId(treasureId)),
                    BountyLootManager.Instance.GetMonsterDropsForLevelBracket(zoneLevel));

                return IncludeZoneGatherableResourceEntries(lootEntries, ResolveGatherableLookupSubAreaId(areaId, subAreaId));
            }

            var targetMonsterIds = BountyTreasureMetadata.TryGetTargets(Effects);
            if (targetMonsterIds.Count > 0)
            {
                lootEntries = BountyLootManager.Instance.GetMonsterDropsForMonsters(targetMonsterIds);
                return IncludeZoneGatherableResourceEntries(lootEntries, ResolveGatherableLookupSubAreaId(areaId, subAreaId));
            }

            lootEntries = FirstNonEmptyLoot(
                BountyLootManager.Instance.GetLootForSubArea(subAreaId, GetRarityFromTreasureId(treasureId)),
                BountyLootManager.Instance.GetMonsterDropsForSubArea(subAreaId),
                BountyLootManager.Instance.GetLootForLevelBracket(zoneLevel, GetRarityFromTreasureId(treasureId)),
                BountyLootManager.Instance.GetMonsterDropsForLevelBracket(zoneLevel));

            return IncludeZoneGatherableResourceEntries(lootEntries, ResolveGatherableLookupSubAreaId(areaId, subAreaId));
        }

        private List<(int itemId, int quantity)> CreateFallbackDrops()
        {
            return new List<(int itemId, int quantity)> { (289, Rng.Next(1, 5)) };
        }

        private void AddEquipmentChanceDrop(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            if (Rng.NextDouble() >= GetEquipmentDropRate(treasureId))
                return;

            AddRandomEquipmentDrop(results, lootEntries, areaId, subAreaId, zoneLevel, treasureId);
        }

        private void AddGuaranteedEquipmentDrop(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            AddRandomEquipmentDrop(results, lootEntries, areaId, subAreaId, zoneLevel, treasureId);
        }

        private void AddRandomEquipmentDrop(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            var equipmentEntries = ResolveEquipmentEntries(lootEntries, areaId, subAreaId, zoneLevel, treasureId);
            if (equipmentEntries.Count == 0)
                return;

            var alreadyAddedIds = new HashSet<int>(results.Select(result => result.itemId));
            var availableEntries = equipmentEntries
                .Where(entry => !alreadyAddedIds.Contains(entry.ItemId))
                .ToList();
            if (availableEntries.Count == 0)
                return;

            var rolledEquipment = availableEntries.OrderBy(x => Rng.Next()).First();
            results.Add((rolledEquipment.ItemId, 1));
        }

        internal static int GetGuaranteedEquipmentCount(int treasureId)
        {
            switch (treasureId)
            {
                case 31704: return 1;  // Legendaire: 1 equipement garanti
                default: return 0;     // Poussiereux/Modeste/Radieux: chance uniquement
            }
        }

        internal static double GetExtraEquipmentChance(int treasureId)
        {
            switch (treasureId)
            {
                case 31704: return 0.25;  // Legendaire: 25% de chance d'un bonus
                default: return 0.0;
            }
        }

        private List<BountyLootEntry> ResolveEquipmentEntries(List<BountyLootEntry> primaryEntries, int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            // Source principale : la TRANCHE DE NIVEAU (level bracket) - c'est elle qui détermine
            // l'équipement qui peut tomber, pas la zone spécifique. Cela permet d'avoir de l'équipement
            // même dans les zones de bas niveau comme Incarnam (la tranche 1-20 contient des zones
            // avec des drops d'équipement).
            foreach (var rarity in GetEquipmentRaritySearchOrder(treasureId))
            {
                var bracketEquipment = new List<BountyLootEntry>();
                bracketEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetLootForLevelBracket(zoneLevel, rarity)));
                bracketEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetMonsterDropsForLevelBracket(zoneLevel)));
                bracketEquipment = MergeLootEntriesByItem(bracketEquipment);

                if (bracketEquipment.Count > 0)
                {
                    Logger.Debug($"[TreasureChestItem] {Template.Name} used level bracket equipment (bracket level {zoneLevel}, rarity {rarity}) for Area {FormatAreaId(areaId)} / SubArea {subAreaId}.");
                    return bracketEquipment;
                }
            }

            // Fallback : équipement déjà présent dans les loot entries (au cas où)
            var primaryEquipment = GetEquipmentEntries(primaryEntries);
            if (primaryEquipment.Count > 0)
                return primaryEquipment;

            // Dernier recours : équipement scopé sur la zone (subareas de l'area)
            return ResolveScopedEquipmentEntries(areaId, subAreaId, zoneLevel, treasureId);
        }

        private List<BountyLootEntry> ResolveScopedEquipmentEntries(int? areaId, int subAreaId, int zoneLevel, int treasureId)
        {
            var scopedSubAreaIds = ResolveScopedEquipmentSubAreaIds(areaId, subAreaId, zoneLevel);

            foreach (var rarity in GetEquipmentRaritySearchOrder(treasureId))
            {
                var rarityEquipment = new List<BountyLootEntry>();
                foreach (var scopedSubAreaId in scopedSubAreaIds)
                    rarityEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetLootForSubArea(scopedSubAreaId, rarity)));

                rarityEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetLootForLevelBracket(zoneLevel, rarity)));
                rarityEquipment = MergeLootEntriesByItem(rarityEquipment);

                if (rarityEquipment.Count > 0)
                    return rarityEquipment;
            }

            var monsterEquipment = new List<BountyLootEntry>();
            foreach (var scopedSubAreaId in scopedSubAreaIds)
                monsterEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetMonsterDropsForSubArea(scopedSubAreaId)));

            monsterEquipment.AddRange(GetEquipmentEntries(BountyLootManager.Instance.GetMonsterDropsForLevelBracket(zoneLevel)));
            monsterEquipment = MergeLootEntriesByItem(monsterEquipment);
            if (monsterEquipment.Count > 0)
                return monsterEquipment;

            return ResolveTemplateEquipmentEntries(zoneLevel, treasureId);
        }

        private static List<BountyLootEntry> ResolveTemplateEquipmentEntries(int zoneLevel, int treasureId)
        {
            return BuildEquipmentEntriesFromTemplates(ItemManager.Instance.GetTemplates(), zoneLevel, treasureId);
        }

        internal static List<BountyLootEntry> BuildEquipmentEntriesFromTemplates(IEnumerable<ItemTemplate> templates, int zoneLevel, int treasureId)
        {
            if (templates == null)
                return new List<BountyLootEntry>();

            var safeLevel = Math.Max(1, zoneLevel);
            var maxLevel = Math.Max(20, safeLevel + 20);
            var candidates = templates
                .Where(template => template != null
                    && template.Id > 0
                    && !BountyTreasureMetadata.IsBountyTreasureItem(template.Id)
                    && IsEquipmentTypeId(template.TypeId)
                    && template.Level > 0
                    && template.Level <= maxLevel)
                .OrderBy(template => Math.Abs((int)template.Level - safeLevel))
                .ThenBy(template => template.Id)
                .Take(100)
                .Select(template => new BountyLootEntry
                {
                    ItemId = template.Id,
                    MinQuantity = 1,
                    MaxQuantity = 1,
                    DropRate = 1f
                })
                .ToList();

            return MergeLootEntriesByItem(candidates);
        }

        private static List<int> ResolveScopedEquipmentSubAreaIds(int? areaId, int scopeSubAreaId, int zoneLevel)
        {
            if (!areaId.HasValue)
                return scopeSubAreaId > 0 ? new List<int> { scopeSubAreaId } : new List<int>();

            var area = World.Instance.GetArea(areaId.Value);
            if (area?.SubAreas == null)
                return scopeSubAreaId > 0 ? new List<int> { scopeSubAreaId } : new List<int>();

            var maxLevel = Math.Max(1, zoneLevel);
            var subAreaIds = area.SubAreas
                .Where(subArea => subArea.Id > 0 && Math.Max(1, (int)subArea.Record.Level) <= maxLevel)
                .Select(subArea => subArea.Id)
                .Distinct()
                .ToList();

            if (subAreaIds.Count == 0 && scopeSubAreaId > 0)
                subAreaIds.Add(scopeSubAreaId);

            return subAreaIds;
        }

        private List<BountyLootEntry> FirstNonEmptyLoot(params List<BountyLootEntry>[] lootSources)
        {
            return lootSources.FirstOrDefault(source => source != null && source.Count > 0);
        }

        private static int ResolveGatherableLookupSubAreaId(int? areaId, int subAreaId)
        {
            if (subAreaId > 0)
                return subAreaId;

            if (!areaId.HasValue)
                return 0;

            var area = World.Instance.GetArea(areaId.Value);
            return area?.SubAreas
                .Select(entry => entry.Id)
                .FirstOrDefault(id => id > 0) ?? 0;
        }

        private static List<BountyLootEntry> IncludeZoneGatherableResourceEntries(List<BountyLootEntry> lootEntries, int lookupSubAreaId)
        {
            var targets = lookupSubAreaId > 0
                ? BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(lookupSubAreaId)
                : new List<BountyZoneItemsResolver.HarvestableItemTarget>();

            return IncludeGatherableResourceEntries(lootEntries, targets);
        }

        internal static List<BountyLootEntry> IncludeGatherableResourceEntries(List<BountyLootEntry> lootEntries,
            IEnumerable<BountyZoneItemsResolver.HarvestableItemTarget> targets)
        {
            var entries = lootEntries != null
                ? new List<BountyLootEntry>(lootEntries)
                : new List<BountyLootEntry>();

            if (targets == null)
                return entries;

            foreach (var target in targets.Where(target => target.ItemId > 0))
            {
                entries.Add(new BountyLootEntry
                {
                    ItemId = target.ItemId,
                    MinQuantity = 1,
                    MaxQuantity = ResolveGatherableRewardMaxQuantity(target.LevelMin),
                    DropRate = 0.35f
                });
            }

            return MergeResourceEntriesByItem(entries);
        }

        private static int ResolveGatherableRewardMaxQuantity(int levelMin)
        {
            if (levelMin <= 20)
                return 6;

            if (levelMin <= 60)
                return 4;

            if (levelMin <= 120)
                return 3;

            return 2;
        }

        private static List<BountyLootEntry> MergeResourceEntriesByItem(IEnumerable<BountyLootEntry> lootEntries)
        {
            if (lootEntries == null)
                return new List<BountyLootEntry>();

            return lootEntries
                .Where(entry => entry != null && entry.ItemId > 0)
                .GroupBy(entry => entry.ItemId)
                .Select(group => new BountyLootEntry
                {
                    ItemId = group.Key,
                    MinQuantity = group.Min(entry => entry.MinQuantity),
                    MaxQuantity = group.Max(entry => entry.MaxQuantity),
                    DropRate = group.Max(entry => entry.DropRate)
                })
                .ToList();
        }

        private List<BountyLootEntry> GetEquipmentEntries(List<BountyLootEntry> lootEntries)
        {
            if (lootEntries == null || lootEntries.Count == 0)
                return new List<BountyLootEntry>();

            return MergeLootEntriesByItem(lootEntries.Where(entry => IsEquipment(entry.ItemId)));
        }

        private List<BountyLootEntry> GetDofusEntries(List<BountyLootEntry> lootEntries)
        {
            if (lootEntries == null || lootEntries.Count == 0)
                return new List<BountyLootEntry>();

            return MergeLootEntriesByItem(lootEntries.Where(entry => IsDofus(entry.ItemId)));
        }

        private static List<BountyLootEntry> MergeLootEntriesByItem(IEnumerable<BountyLootEntry> lootEntries)
        {
            if (lootEntries == null)
                return new List<BountyLootEntry>();

            return lootEntries
                .GroupBy(entry => entry.ItemId)
                .Select(group => group.OrderByDescending(entry => entry.DropRate).First())
                .ToList();
        }

        private void AddResourceDrops(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int count)
        {
            var resourceEntries = lootEntries
                .Where(e => !IsEquipment(e.ItemId) && !IsDofus(e.ItemId) && !IsCosmetic(e.ItemId))
                .ToList();
            var remainingSlots = count - results.Count;
            if (remainingSlots <= 0 || resourceEntries.Count == 0)
            {
                return;
            }

            var rolledResources = resourceEntries
                .OrderBy(x => Rng.Next())
                .Take(remainingSlots);

            foreach (var entry in rolledResources)
            {
                var qty = Rng.Next(entry.MinQuantity, Math.Min(entry.MaxQuantity + 1, 20));
                results.Add((entry.ItemId, qty));
            }
        }

        private void AddDofusBonusDrop(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int treasureId)
        {
            var dropRate = GetDofusDropRate(treasureId);
            if (dropRate <= 0 || Rng.NextDouble() >= dropRate)
                return;

            var alreadyAddedIds = new HashSet<int>(results.Select(result => result.itemId));
            var dofusEntries = GetDofusEntries(lootEntries)
                .Where(entry => !alreadyAddedIds.Contains(entry.ItemId))
                .ToList();
            if (dofusEntries.Count == 0)
                return;

            var selected = dofusEntries.OrderBy(x => Rng.Next()).First();
            results.Add((selected.ItemId, 1));
        }

        /// <summary>
        /// Rare cosmetic bonus: each opened chest has a small chance (see
        /// <see cref="GetCosmeticDropChance"/>) to contain one cosmetic item.
        /// Cosmetics never enter the regular resource pool.
        /// </summary>
        private void AddCosmeticChanceDrop(List<(int itemId, int quantity)> results, List<BountyLootEntry> lootEntries, int treasureId)
        {
            if (Rng.NextDouble() >= GetCosmeticDropChance(treasureId))
                return;

            var alreadyAddedIds = new HashSet<int>(results.Select(result => result.itemId));
            var cosmeticEntries = lootEntries
                .Where(entry => !alreadyAddedIds.Contains(entry.ItemId) && IsCosmetic(entry.ItemId))
                .ToList();
            if (cosmeticEntries.Count == 0)
                return;

            var selected = cosmeticEntries.OrderBy(x => Rng.Next()).First();
            results.Add((selected.ItemId, 1));
            Logger.Debug($"[TreasureChestItem] {Owner.Name} rolled a cosmetic drop from {Template.Name}: {selected.ItemId}");
        }

        /// <summary>
        /// Check if item is equipment (weapon, hat, cape, etc.)
        /// Types: 1=Amulet, 2=Bow, 3=Wand, 4=Staff, 5=Dagger, 6=Sword, 7=Hammer, 8=Shovel, etc.
        /// </summary>
        private bool IsEquipment(int itemId)
        {
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            if (template == null) return false;

            return IsEquipmentTypeId(template.TypeId);
        }

        internal static bool IsEquipmentTypeId(uint typeId)
        {
            // Verite client: ItemTypes.d2o categoryId == 0 (EQUIPMENT_CATEGORY).
            // 2.51: 1-11,16,17,19-22,81,82,102,113,114,151 (+18 familier, +177/199 exclus design).
            // 2.73: 81/102/177 supprimes, 113/199 passes cat5. Union garde 81/102/113 pour le loot 2.51.
            // Exclus volontairement: 18 familier + 121 montilier (jamais dans les tresors, cf. PetManager),
            // 89/164/177/199 cosmetiques (tirage bonus 5% separe).
            // 103-112,115,116,118,119,189 sont des ressources/consommables (cat 1-2), pas de l'equipement.
            var equipTypes = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 16, 17, 19, 20, 21, 22, 81, 82, 102, 113, 114, 151 };
            return equipTypes.Contains((int)typeId);
        }

        private bool IsDofus(int itemId)
        {
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            return template != null && IsDofusType(template.TypeId);
        }

        private bool IsCosmetic(int itemId)
        {
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            return template != null && IsCosmeticTypeId(template.TypeId);
        }

        /// <summary>
        /// Get equipment drop rate based on treasure tier.
        /// Equipment starts at Modeste and scales upward by treasure quality.
        /// </summary>
        internal static double GetEquipmentDropRate(int treasureId)
        {
            switch (treasureId)
            {
                case 31701: return 0.01;  // Poussiereux/Common: 1% de chance
                case 31702: return 0.15;  // Modeste/Rare: 15% de chance
                case 31703: return 0.50;  // Radieux/Epic: 50% de chance
                case 31704: return 0.0;   // Legendaire: equipement garanti + 25% bonus
                default: return 0.0;
            }
        }

        internal static double GetDofusDropRate(int treasureId)
        {
            switch (treasureId)
            {
                case 31704: return 0.005;  // Legendary: ultra-rare bonus roll, 1 Dofus max
                default: return 0.0;
            }
        }

        /// <summary>
        /// Chance for a treasure chest to contain one cosmetic item (pure vanity
        /// items only). Kept deliberately low: cosmetics used to flood the resource
        /// pool of every chest.
        /// </summary>
        internal static double GetCosmeticDropChance(int treasureId)
        {
            return 0.05; // 5% per opened chest, all tiers
        }

        /// <summary>
        /// Pure cosmetic item types (appearance/vanity only, no combat stats):
        /// 89=Cadeau, 164=Vêtement, 177=Objet d'apparat, 199=Costume.
        /// Note: familiers (18) are intentionally NOT cosmetics: they carry stats.
        /// </summary>
        internal static bool IsCosmeticTypeId(uint typeId)
        {
            return typeId == 89
                || typeId == 164
                || typeId == 177
                || typeId == 199;
        }

        internal static bool IsDofusType(uint typeId)
        {
            return typeId == (uint)ItemTypeEnum.DOFUS;
        }

        internal static IReadOnlyList<string> GetEquipmentRaritySearchOrder(int treasureId)
        {
            switch (treasureId)
            {
                case 31701: return new[] { "COMMON", "RARE", "EPIC", "LEGENDARY" };
                case 31702: return new[] { "RARE", "EPIC", "LEGENDARY" };
                case 31703: return new[] { "EPIC", "LEGENDARY", "RARE" };
                case 31704: return new[] { "LEGENDARY", "EPIC" };
                default: return new[] { GetRarityFromTreasureId(treasureId), "EPIC", "LEGENDARY" };
            }
        }

        internal static string GetRarityFromTreasureId(int treasureId)
        {
            switch (treasureId)
            {
                case 31701: return "COMMON";
                case 31702: return "RARE";
                case 31703: return "EPIC";
                case 31704: return "LEGENDARY";
                default: return "COMMON";
            }
        }

        private static string FormatAreaId(int? areaId)
        {
            return areaId.HasValue ? areaId.Value.ToString() : "none";
        }
    }
}

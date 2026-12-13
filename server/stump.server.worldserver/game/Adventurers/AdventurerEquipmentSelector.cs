using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Selects and applies real inventory equipment for runtime adventurers.
    /// Scores complete loadouts so element, vitality, and coherent sets beat
    /// isolated tutorial AP/MP pieces.
    /// </summary>
    public static class AdventurerEquipmentSelector
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static readonly Random Random = new Random();
        private static readonly object RandomLock = new object();

        /// <summary>
        /// Max item ID allowed (ObjectGID signed short limit).
        /// </summary>
        private const int MaxItemId = 32767;

        private const double PrimaryStatWeight = 3.5;
        private const double VitalityWeight = 2.25;
        private const double OffElementStatWeight = 0;
        private const double OffElementPenaltyWeight = 0.25;
        private const double ApWeight = 140;
        private const double MpWeight = 110;
        private const double RangeWeight = 25;
        private const double FixedDamageWeight = 7;
        private const double PowerWeight = 2;
        private const double WisdomWeight = 0.25;
        private const double ItemLevelWeight = 0.25;
        private const double SetBonusWeight = 1.15;
        private const double SetCohesionWeight = 15;
        private const double FirstApThresholdBonus = 425;
        private const double AdditionalApThresholdBonus = 90;
        private const double FirstMpThresholdBonus = 60;
        private const int MaxSetItemsToEnumerate = 8;

        /// <summary>
        /// Stat-to-level ratio multiplier for GM item detection.
        /// An item is considered overpowered if its highest single effect
        /// exceeds (item.Level * StatLevelMultiplier + StatLevelBase).
        /// This catches Level-1 GM items with absurd stats (e.g. +19998 Vit)
        /// while allowing legitimate high-level items.
        /// </summary>
        private const int StatLevelMultiplier = 5;
        private const int StatLevelBase = 50;
        private const int MaxItemLevelBonus = 20;

        private static readonly ElementType[] OffensiveElements =
        {
            ElementType.Fire,
            ElementType.Water,
            ElementType.Earth,
            ElementType.Air,
        };

        /// <summary>
        /// Known broken/test/moderation templates. Keep this explicit so live issues
        /// can be blocked without changing the automatic filters.
        /// </summary>
        private static readonly HashSet<int> DeniedTemplateIds = new HashSet<int>
        {
            // Tutorial / beginner / "Intrépide" gear. These items are useful
            // for the client tutorial but should never be auto-selected as
            // adventurer combat equipment.
            10784, // Amulette du Débutant / Amulette de l'intrépide
            10785, // Anneau du Débutant / Anneau de l'intrépide
            10786,
            10787,
            10788,
            10789,
            10790,
            10791,
            10792,
            10793,
            10794, // Bottes du Débutant / Bottes de l'intrépide
            10795,
            10796,
            10797,
            10798, // Bouclier du Débutant / Bouclier de l'intrépide
            10799, // Ceinture du Débutant
            10800, // Cape du Débutant / Cape de l'intrépide
            10801, // Chapeau du Débutant
            19116, // Bouclier Invisible (cosmetic/non-combat template)
        };

        private static readonly HashSet<EffectsEnum> UsefulEffects = new HashSet<EffectsEnum>
        {
            EffectsEnum.Effect_AddStrength,
            EffectsEnum.Effect_AddIntelligence,
            EffectsEnum.Effect_AddChance,
            EffectsEnum.Effect_AddAgility,
            EffectsEnum.Effect_AddVitality,
            EffectsEnum.Effect_AddWisdom,
            EffectsEnum.Effect_AddAP_111,
            EffectsEnum.Effect_AddMP,
            EffectsEnum.Effect_AddMP_128,
            EffectsEnum.Effect_AddRange,
            EffectsEnum.Effect_AddRange_136,
            EffectsEnum.Effect_AddDamageBonus,
            EffectsEnum.Effect_AddDamageBonus_121,
            EffectsEnum.Effect_AddDamageBonusPercent,
            EffectsEnum.Effect_IncreaseDamage_138,
            EffectsEnum.Effect_AddNeutralDamageBonus,
            EffectsEnum.Effect_AddEarthDamageBonus,
            EffectsEnum.Effect_AddFireDamageBonus,
            EffectsEnum.Effect_AddWaterDamageBonus,
            EffectsEnum.Effect_AddAirDamageBonus,
        };

        /// <summary>
        /// Slot → allowed ItemTypeEnum values.
        /// </summary>
        private static readonly Dictionary<CharacterInventoryPositionEnum, ItemTypeEnum[]> SlotTypes =
            new Dictionary<CharacterInventoryPositionEnum, ItemTypeEnum[]>
            {
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT, new[] { ItemTypeEnum.CHAPEAU } },
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE, new[] { ItemTypeEnum.CAPE } },
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET, new[] { ItemTypeEnum.AMULETTE } },
                { CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT, new[] { ItemTypeEnum.ANNEAU } },
                { CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT, new[] { ItemTypeEnum.ANNEAU } },
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT, new[] { ItemTypeEnum.CEINTURE } },
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS, new[] { ItemTypeEnum.BOTTES } },
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON, new[] {
                    ItemTypeEnum.ÉPÉE, ItemTypeEnum.ARC, ItemTypeEnum.BAGUETTE,
                    ItemTypeEnum.BÂTON, ItemTypeEnum.DAGUE, ItemTypeEnum.MARTEAU,
                    ItemTypeEnum.PELLE, ItemTypeEnum.HACHE, ItemTypeEnum.ARBALÈTE
                }},
                { CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD, new[] { ItemTypeEnum.BOUCLIER } },
            };

        /// <summary>
        /// Ordered list of slots to fill. Weapon before Shield so we can check 2-hand.
        /// Rings ordered: LEFT then RIGHT for dedup.
        /// </summary>
        private static readonly CharacterInventoryPositionEnum[] SlotOrder =
        {
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET,
            CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT,
            CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON,
            CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD,
        };

        /// <summary>
        /// Selects best items per equipment slot for a adventurer.
        /// </summary>
        /// <param name="level">Adventurer level (= owner level)</param>
        /// <param name="primaryStat">Dominant element stat from AdventurerElementAnalyzer</param>
        /// <returns>Dictionary mapping each filled slot to its best ItemTemplate</returns>
        public static Dictionary<CharacterInventoryPositionEnum, ItemTemplate> Select(int level, EffectsEnum primaryStat)
            => Select(level, ToElement(primaryStat), 0);

        public static Dictionary<CharacterInventoryPositionEnum, ItemTemplate> Select(int level, ElementType element)
            => Select(level, element, 0);

        public static Dictionary<CharacterInventoryPositionEnum, ItemTemplate> Select(int level, ElementType element, int basePrimaryStat)
        {
            // Pre-filter: all equippable items under level and ID limit, excluding GM/admin items
            var allItems = ItemManager.Instance.GetTemplates()
                .Where(t => IsCandidate(t, level))
                .ToList();

            // Build a lookup by ItemTypeEnum for fast access
            var itemsByType = new Dictionary<ItemTypeEnum, List<ItemTemplate>>();
            foreach (var item in allItems)
            {
                var typeEnum = (ItemTypeEnum)item.Type.Id;
                if (!itemsByType.ContainsKey(typeEnum))
                    itemsByType[typeEnum] = new List<ItemTemplate>();
                itemsByType[typeEnum].Add(item);
            }

            var loadouts = new List<LoadoutCandidate>
            {
                BuildLoadout(Enumerable.Empty<ItemTemplate>(), itemsByType, element, basePrimaryStat)
            };

            foreach (var seedItems in BuildSetSeeds(allItems, element))
            {
                var loadout = BuildLoadout(seedItems, itemsByType, element, basePrimaryStat);
                if (loadout.Items.Count > 0)
                    loadouts.Add(loadout);
            }

            var best = loadouts
                .Where(loadout => loadout.Items.Count > 0 && loadout.Score > 0)
                .OrderByDescending(loadout => loadout.Score)
                .ThenByDescending(loadout => loadout.SetItemCount)
                .ThenByDescending(loadout => loadout.AverageLevel)
                .FirstOrDefault();

            var result = best?.Items ?? new Dictionary<CharacterInventoryPositionEnum, ItemTemplate>();

            return result;
        }

        public static bool EnsureEquipped(BotCharacter adventurer, ElementType? preferredElement = null)
        {
            if (adventurer == null)
                return false;

            if (adventurer.Inventory == null || adventurer.Spells == null)
            {
                logger.Warn("AdventurerEquipmentSelector.EnsureEquipped: adventurer {0} has no inventory/spells", adventurer.Name);
                return false;
            }

            var spells = adventurer.Spells.GetSpells()
                .Select(cs => new Spell(cs.Template, (byte)cs.CurrentLevel))
                .ToList();

            var allowedElements = OffensiveElements
                .Where(candidateElement => IsElementRouteAvailable(
                    adventurer,
                    spells,
                    candidateElement))
                .ToArray();
            var robustElements = allowedElements
                .Where(candidateElement => IsRobustElement(spells, candidateElement))
                .ToList();
            var requestedElement = preferredElement ?? adventurer.ForcedElement;
            var element = requestedElement.HasValue
                && IsElementRouteAvailable(
                    adventurer,
                    spells,
                    requestedElement.Value)
                && IsViableElement(spells, requestedElement.Value)
                ? requestedElement
                : ChooseViableElement(spells, robustElements, allowedElements);
            if (!element.HasValue)
            {
                logger.Warn("AdventurerEquipmentSelector: no viable offensive element for adventurer {0} at level {1}", adventurer.Name, adventurer.Level);
                return false;
            }

            if (requestedElement.HasValue && requestedElement.Value != element.Value)
            {
                logger.Warn("AdventurerEquipmentSelector: requested element {0} is not viable for adventurer {1}; using {2}",
                    requestedElement.Value, adventurer.Name, element.Value);
            }

            adventurer.ForcedElement = element.Value;
            adventurer.RebuildAdventurerCombatStats(element.Value);

            var selected = Select(adventurer.Level, element.Value, GetBasePrimaryStat(adventurer, element.Value));
            if (HasAutoEquipment(adventurer, selected))
                return true;

            foreach (var equipped in adventurer.Inventory.GetEquipedItems().ToArray())
                adventurer.Inventory.MoveItem(equipped, CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED, true);

            var equippedCount = 0;

            foreach (var kvp in selected)
            {
                var item = ItemManager.Instance.CreatePlayerItem(adventurer, kvp.Value, 1, true);
                if (item == null)
                    continue;

                item.Record.IsNew = true;
                var added = adventurer.Inventory.AddItem(item, false);
                if (added == null)
                    continue;

                var moved = adventurer.Inventory.MoveItem(added, kvp.Key, true);
                if (moved != null && moved.IsEquiped())
                    equippedCount++;
            }

            adventurer.UpdateLook(false);
            if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
                adventurer.Map.Refresh(adventurer);

            return equippedCount > 0;
        }

        private static bool IsElementRouteAvailable(
            BotCharacter adventurer,
            IReadOnlyCollection<Spell> learnedSpells,
            ElementType element)
        {
            if (!AdventurerElementAvailability.IsAllowed(
                    adventurer.BreedId,
                    element,
                    adventurer.Level))
            {
                return false;
            }

            if (adventurer.BreedId != PlayableBreedEnum.Sadida)
                return true;

            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = adventurer.Level,
                    RequestedElement = AdventurerElementResolver.FromElementType(element),
                    LearnedSpells = (learnedSpells ?? new Spell[0])
                        .Where(spell => spell?.CurrentSpellLevel != null)
                        .Select(SpellSemanticCache.Get)
                        .Where(semantic => semantic != null)
                        .ToArray()
                });

            return route.Available;
        }

        public static ElementType? ChooseViableElement(IEnumerable<Spell> spells)
        {
            return ChooseViableElement(spells, null);
        }

        private static ElementType? ChooseViableElement(IEnumerable<Spell> spells, IReadOnlyCollection<ElementType> preferredViable)
        {
            return ChooseViableElement(spells, preferredViable, OffensiveElements);
        }

        private static ElementType? ChooseViableElement(
            IEnumerable<Spell> spells,
            IReadOnlyCollection<ElementType> preferredViable,
            IEnumerable<ElementType> allowedElements)
        {
            var viable = (allowedElements ?? OffensiveElements)
                .Where(element => IsViableElement(spells, element))
                .ToList();

            if (!viable.Any())
                return null;

            if (preferredViable != null && preferredViable.Any())
                viable = viable.Where(preferredViable.Contains).ToList();

            lock (RandomLock)
                return viable[Random.Next(viable.Count)];
        }

        private static bool IsRobustElement(IEnumerable<Spell> spells, ElementType element)
        {
            if (spells == null)
                return false;

            return spells
                .Where(spell => IsStrictDamageSpellForElement(spell, element))
                .Any(IsReliableContactDamageSpell);
        }

        private static bool IsViableElement(IEnumerable<Spell> spells, ElementType element)
        {
            if (spells == null)
                return false;

            var strictSpells = spells
                .Where(spell => IsStrictDamageSpellForElement(spell, element))
                .ToList();

            if (!strictSpells.Any())
                return false;

            return strictSpells.Any(IsReliableStandaloneDamageSpell);
        }

        private static bool IsReliableStandaloneDamageSpell(Spell spell)
        {
            var level = spell?.CurrentSpellLevel;
            if (level == null)
                return false;

            var semantic = SpellSemanticCache.Get(spell);
            if (semantic == null || !semantic.Damages.Any(damage =>
                    damage.AverageValue > 0
                    && damage.Duration == 0
                    && damage.Delay == 0))
            {
                return false;
            }

            // A single strict damage spell that is both line-only and LOS-gated is
            // not enough to justify specializing a adventurer into that element.
            return !(level.CastInLine && level.CastTestLos && level.MinRange > 1);
        }

        private static bool IsReliableContactDamageSpell(Spell spell)
        {
            var level = spell?.CurrentSpellLevel;
            if (level == null || level.MinRange > 1)
                return false;

            // Contact fallback must work in messy low-level placements. A spell
            // that is both line-only and LOS-gated is too fragile to make an
            // element "robust" by itself, especially when its zone can clip the
            // owner or another ally.
            if (level.CastInLine && level.CastTestLos)
                return false;

            return IsReliableStandaloneDamageSpell(spell);
        }

        private static bool IsStrictDamageSpellForElement(Spell spell, ElementType element)
        {
            if (spell == null)
                return false;

            var semantic = SpellSemanticCache.Get(spell);
            if (semantic?.Damages == null || semantic.TotalAverageDamage <= 0)
                return false;

            var damageElements = semantic.Damages
                .Select(damage => damage.Element)
                .Where(IsOffensiveElement)
                .Distinct()
                .ToList();

            return damageElements.Any()
                && damageElements.All(spellElement => spellElement == element);
        }

        private static bool IsOffensiveElement(ElementType element)
        {
            return element == ElementType.Fire
                || element == ElementType.Water
                || element == ElementType.Earth
                || element == ElementType.Air
                || element == ElementType.Neutral;
        }

        /// <summary>
        /// Scores an item around the adventurer's actual damage element and HP pool.
        /// AP/MP/PO are useful secondary bonuses, not substitutes for a real build.
        /// </summary>
        public static double ScoreItem(ItemTemplate item, EffectsEnum primaryStat)
            => ScoreItem(item, ToElement(primaryStat));

        public static double ScoreItem(ItemTemplate item, ElementType element)
        {
            double score = 0;

            if (item.Effects == null)
                return score;

            foreach (var effect in item.Effects)
            {
                score += ScoreEffect(effect, element);
            }

            score += (int)item.Level * ItemLevelWeight;

            return score;
        }

        private static LoadoutCandidate BuildLoadout(
            IEnumerable<ItemTemplate> seedItems,
            Dictionary<ItemTypeEnum, List<ItemTemplate>> itemsByType,
            ElementType element,
            int basePrimaryStat)
        {
            var result = new Dictionary<CharacterInventoryPositionEnum, ItemTemplate>();
            var usedTemplateIds = new HashSet<int>();
            var seeds = (seedItems ?? Enumerable.Empty<ItemTemplate>())
                .Where(item => item != null)
                .OrderBy(item => GetFirstSlotIndex(item))
                .ThenByDescending(item => ScoreItem(item, element))
                .ThenByDescending(item => item.Level)
                .ThenBy(item => item.Id)
                .ToList();

            foreach (var slot in SlotOrder)
            {
                var seed = seeds
                    .Where(item => !usedTemplateIds.Contains(item.Id)
                        && IsCompatibleWithSlot(item, slot)
                        && CanPlaceItem(result, item, slot))
                    .OrderByDescending(item => ScoreItem(item, element))
                    .ThenByDescending(item => item.Level)
                    .ThenBy(item => item.Id)
                    .FirstOrDefault();

                if (seed != null)
                    PlaceItem(result, usedTemplateIds, seed, slot);
            }

            foreach (var slot in SlotOrder)
            {
                if (result.ContainsKey(slot))
                    continue;

                var candidates = GetCandidatesForSlot(itemsByType, slot)
                    .Where(item => !usedTemplateIds.Contains(item.Id) && CanPlaceItem(result, item, slot))
                    .ToList();
                var elementalCandidates = candidates
                    .Where(item => HasItemElementAffinity(item, element))
                    .ToList();
                if (elementalCandidates.Count > 0)
                    candidates = elementalCandidates;

                var scored = candidates
                    .Select(item => new { Item = item, Score = ScoreItem(item, element) })
                    .Where(x => x.Score > 0)
                    .OrderByDescending(x => x.Score)
                    .ThenByDescending(x => x.Item.Level)
                    .ThenBy(x => x.Item.Id)
                    .FirstOrDefault();

                if (scored != null)
                    PlaceItem(result, usedTemplateIds, scored.Item, slot);
            }

            return new LoadoutCandidate(result, ScoreLoadout(result.Values, element, basePrimaryStat));
        }

        private static IEnumerable<List<ItemTemplate>> BuildSetSeeds(List<ItemTemplate> allItems, ElementType element)
        {
            foreach (var group in allItems
                .Where(item => item.ItemSetId > 0 && item.ItemSet != null)
                .GroupBy(item => item.ItemSetId))
            {
                var setItems = group
                    .OrderByDescending(item => ScoreItem(item, element))
                    .ThenByDescending(item => item.Level)
                    .ThenBy(item => item.Id)
                    .Take(MaxSetItemsToEnumerate)
                    .ToList();

                if (setItems.Count < 2)
                    continue;

                if (!IsUsefulSetForElement(setItems, element))
                    continue;

                for (var count = 2; count <= setItems.Count; count++)
                {
                    yield return setItems.Take(count).ToList();
                }
            }
        }

        private static IEnumerable<ItemTemplate> GetCandidatesForSlot(
            Dictionary<ItemTypeEnum, List<ItemTemplate>> itemsByType,
            CharacterInventoryPositionEnum slot)
        {
            ItemTypeEnum[] allowedTypes;
            if (!SlotTypes.TryGetValue(slot, out allowedTypes))
                return Enumerable.Empty<ItemTemplate>();

            var candidates = new List<ItemTemplate>();
            foreach (var typeEnum in allowedTypes)
            {
                List<ItemTemplate> typedItems;
                if (itemsByType.TryGetValue(typeEnum, out typedItems))
                    candidates.AddRange(typedItems);
            }

            return candidates;
        }

        private static double ScoreLoadout(IEnumerable<ItemTemplate> items, ElementType element, int basePrimaryStat)
        {
            var itemList = items.Where(item => item != null).ToList();
            var stats = new LoadoutStats();
            foreach (var item in itemList)
            {
                stats.ItemLevels += (int)item.Level;

                if (item.Effects == null)
                    continue;

                foreach (var effect in item.Effects)
                    AddEffect(stats, effect, element);
            }

            if (!stats.HasElementAffinity)
                return 0;

            var score = ScoreStats(stats, basePrimaryStat);

            foreach (var group in itemList
                .Where(item => item.ItemSetId > 0 && item.ItemSet != null)
                .GroupBy(item => item.ItemSetId))
            {
                var count = group.Count();
                if (count < 2)
                    continue;

                var itemSet = group.First().ItemSet;
                var setBonusStats = new LoadoutStats();
                foreach (var effect in itemSet.GetEffects(count))
                    AddEffect(setBonusStats, effect, element);

                if (!setBonusStats.HasElementAffinity && !stats.HasElementAffinity)
                    continue;

                var setBonusScore = ScoreStats(setBonusStats, basePrimaryStat + stats.Primary + stats.Power);
                if (setBonusScore > 0)
                    score += setBonusScore * SetBonusWeight + count * SetCohesionWeight;

                stats.Add(setBonusStats);
            }

            return score;
        }

        private static double ScoreEffect(EffectBase effect, ElementType element)
        {
            var effectValue = GetEffectValue(effect);
            if (effectValue <= 0)
                return 0;

            if (effect.EffectId == GetPrimaryStat(element))
                return effectValue * PrimaryStatWeight;

            if (IsPrimaryStatReduction(effect.EffectId, element))
                return -effectValue * PrimaryStatWeight;

            if (IsElementStat(effect.EffectId))
                return effectValue * OffElementStatWeight;

            if (IsElementStatReduction(effect.EffectId))
                return -effectValue * OffElementPenaltyWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddVitality)
                return effectValue * VitalityWeight;

            if (effect.EffectId == EffectsEnum.Effect_SubVitality)
                return -effectValue * VitalityWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddAP_111)
                return effectValue * ApWeight;

            if (effect.EffectId == EffectsEnum.Effect_SubAP)
                return -effectValue * ApWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddMP || effect.EffectId == EffectsEnum.Effect_AddMP_128)
                return effectValue * MpWeight;

            if (effect.EffectId == EffectsEnum.Effect_SubMP)
                return -effectValue * MpWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddRange || effect.EffectId == EffectsEnum.Effect_AddRange_136)
                return effectValue * RangeWeight;

            if (effect.EffectId == EffectsEnum.Effect_SubRange || effect.EffectId == EffectsEnum.Effect_SubRange_135)
                return -effectValue * RangeWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddDamageBonus || effect.EffectId == EffectsEnum.Effect_AddDamageBonus_121)
                return effectValue * FixedDamageWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddDamageBonusPercent || effect.EffectId == EffectsEnum.Effect_IncreaseDamage_138)
                return effectValue * PowerWeight;

            if (IsPrimaryFixedDamage(effect.EffectId, element))
                return effectValue * FixedDamageWeight;

            if (effect.EffectId == EffectsEnum.Effect_AddWisdom)
                return effectValue * WisdomWeight;

            return 0;
        }

        private static double ScoreStats(LoadoutStats stats, int basePrimaryStat)
        {
            var score =
                stats.Primary * PrimaryStatWeight
                + stats.Vitality * VitalityWeight
                + stats.OffElement * OffElementStatWeight
                + stats.Ap * ApWeight
                + stats.Mp * MpWeight
                + stats.Range * RangeWeight
                + stats.FixedDamage * FixedDamageWeight
                + stats.Power * PowerWeight
                + stats.Wisdom * WisdomWeight
                + stats.ItemLevels * ItemLevelWeight;

            if (stats.Ap > 0)
            {
                var effectivePrimary = Math.Max(0, basePrimaryStat) + stats.Primary + stats.Power;
                score += FirstApThresholdBonus + Math.Min(220, effectivePrimary * 0.75);
                if (stats.Ap > 1)
                    score += (stats.Ap - 1) * AdditionalApThresholdBonus;
            }

            if (stats.Mp > 0)
                score += FirstMpThresholdBonus;

            return score;
        }

        private static void AddEffect(LoadoutStats stats, EffectBase effect, ElementType element)
        {
            var effectValue = GetEffectValue(effect);
            if (effectValue <= 0)
                return;

            if (effect.EffectId == GetPrimaryStat(element))
                stats.Primary += effectValue;
            else if (IsPrimaryStatReduction(effect.EffectId, element))
                stats.Primary -= effectValue;
            else if (IsElementStat(effect.EffectId))
                stats.OffElement += effectValue;
            else if (IsElementStatReduction(effect.EffectId))
                stats.OffElement -= effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddVitality)
                stats.Vitality += effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_SubVitality)
                stats.Vitality -= effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddAP_111)
                stats.Ap += effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_SubAP)
                stats.Ap -= effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddMP || effect.EffectId == EffectsEnum.Effect_AddMP_128)
                stats.Mp += effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_SubMP)
                stats.Mp -= effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddRange || effect.EffectId == EffectsEnum.Effect_AddRange_136)
                stats.Range += effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_SubRange || effect.EffectId == EffectsEnum.Effect_SubRange_135)
                stats.Range -= effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddDamageBonus || effect.EffectId == EffectsEnum.Effect_AddDamageBonus_121)
                stats.FixedDamage += effectValue;
            else if (effect.EffectId == EffectsEnum.Effect_AddDamageBonusPercent || effect.EffectId == EffectsEnum.Effect_IncreaseDamage_138)
                stats.Power += effectValue;
            else if (IsPrimaryFixedDamage(effect.EffectId, element))
            {
                stats.FixedDamage += effectValue;
                stats.PrimaryFixedDamage += effectValue;
            }
            else if (effect.EffectId == EffectsEnum.Effect_AddWisdom)
                stats.Wisdom += effectValue;
        }

        internal static bool HasItemElementAffinity(ItemTemplate item, ElementType element)
        {
            if (item?.Effects == null)
                return false;

            var stats = new LoadoutStats();
            foreach (var effect in item.Effects)
                AddEffect(stats, effect, element);

            return stats.HasElementAffinity;
        }

        internal static bool IsUsefulSetForElement(IEnumerable<ItemTemplate> setItems, ElementType element)
        {
            var itemList = setItems.Where(item => item != null).ToList();
            if (itemList.Count < 2)
                return false;

            var stats = new LoadoutStats();
            foreach (var item in itemList)
            {
                if (item.Effects == null)
                    continue;

                foreach (var effect in item.Effects)
                    AddEffect(stats, effect, element);
            }

            var itemSet = itemList.First().ItemSet;
            if (itemSet != null)
            {
                foreach (var effect in itemSet.GetEffects(itemList.Count))
                    AddEffect(stats, effect, element);
            }

            return stats.HasElementAffinity;
        }

        private static bool CanPlaceItem(
            Dictionary<CharacterInventoryPositionEnum, ItemTemplate> loadout,
            ItemTemplate item,
            CharacterInventoryPositionEnum slot)
        {
            if (!IsCompatibleWithSlot(item, slot) || loadout.ContainsKey(slot))
                return false;

            if (slot == CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD && HasTwoHandedWeapon(loadout))
                return false;

            if (slot == CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON
                && item.TwoHanded
                && loadout.ContainsKey(CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD))
            {
                return false;
            }

            return true;
        }

        private static void PlaceItem(
            Dictionary<CharacterInventoryPositionEnum, ItemTemplate> loadout,
            HashSet<int> usedTemplateIds,
            ItemTemplate item,
            CharacterInventoryPositionEnum slot)
        {
            loadout[slot] = item;
            usedTemplateIds.Add(item.Id);
        }

        private static bool IsCompatibleWithSlot(ItemTemplate item, CharacterInventoryPositionEnum slot)
        {
            if (item == null || item.Type == null)
                return false;

            ItemTypeEnum[] allowedTypes;
            return SlotTypes.TryGetValue(slot, out allowedTypes)
                && allowedTypes.Contains((ItemTypeEnum)item.Type.Id);
        }

        private static bool HasTwoHandedWeapon(Dictionary<CharacterInventoryPositionEnum, ItemTemplate> loadout)
        {
            ItemTemplate weapon;
            return loadout.TryGetValue(CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON, out weapon)
                && weapon.TwoHanded;
        }

        private static int GetFirstSlotIndex(ItemTemplate item)
        {
            for (var index = 0; index < SlotOrder.Length; index++)
            {
                if (IsCompatibleWithSlot(item, SlotOrder[index]))
                    return index;
            }

            return SlotOrder.Length;
        }

        private static bool HasAutoEquipment(BotCharacter adventurer, Dictionary<CharacterInventoryPositionEnum, ItemTemplate> selected)
        {
            if (selected.Count == 0)
                return false;

            foreach (var kvp in selected)
            {
                var equipped = adventurer.Inventory.TryGetItem(kvp.Key);
                if (equipped == null || equipped.Template.Id != kvp.Value.Id)
                    return false;
            }

            return adventurer.Inventory.GetEquipedItems()
                .Count(item => item.Position != CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED) == selected.Count;
        }

        private static bool IsCandidate(ItemTemplate item, int level)
        {
            if (item == null || item.Type == null)
                return false;

            if (item.Id <= 0 || item.Id > MaxItemId || DeniedTemplateIds.Contains(item.Id))
                return false;

            if (item.Level > level)
                return false;

            if (!string.IsNullOrWhiteSpace(item.Criteria) && item.Criteria != "null")
                return false;

            if (item.Effects == null || !item.Effects.Any(effect => UsefulEffects.Contains(effect.EffectId) && GetEffectValue(effect) > 0))
                return false;

            if (!SlotTypes.Values.SelectMany(types => types).Contains((ItemTypeEnum)item.Type.Id))
                return false;

            return !IsOverpowered(item);
        }

        private static bool IsElementStat(EffectsEnum effect)
        {
            return effect == EffectsEnum.Effect_AddStrength
                || effect == EffectsEnum.Effect_AddIntelligence
                || effect == EffectsEnum.Effect_AddChance
                || effect == EffectsEnum.Effect_AddAgility;
        }

        private static bool IsElementStatReduction(EffectsEnum effect)
        {
            return effect == EffectsEnum.Effect_SubStrength
                || effect == EffectsEnum.Effect_SubIntelligence
                || effect == EffectsEnum.Effect_SubChance
                || effect == EffectsEnum.Effect_SubAgility;
        }

        private static bool IsPrimaryStatReduction(EffectsEnum effect, ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return effect == EffectsEnum.Effect_SubIntelligence;
                case ElementType.Water:
                    return effect == EffectsEnum.Effect_SubChance;
                case ElementType.Air:
                    return effect == EffectsEnum.Effect_SubAgility;
                case ElementType.Earth:
                case ElementType.Neutral:
                default:
                    return effect == EffectsEnum.Effect_SubStrength;
            }
        }

        private static bool IsPrimaryFixedDamage(EffectsEnum effect, ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return effect == EffectsEnum.Effect_AddFireDamageBonus;
                case ElementType.Water:
                    return effect == EffectsEnum.Effect_AddWaterDamageBonus;
                case ElementType.Air:
                    return effect == EffectsEnum.Effect_AddAirDamageBonus;
                case ElementType.Earth:
                    return effect == EffectsEnum.Effect_AddEarthDamageBonus;
                case ElementType.Neutral:
                    return effect == EffectsEnum.Effect_AddNeutralDamageBonus;
                default:
                    return false;
            }
        }

        private static int GetBasePrimaryStat(BotCharacter adventurer, ElementType element)
        {
            if (adventurer?.Stats == null)
                return 0;

            var field = GetPrimaryField(element);
            var stat = adventurer.Stats[field];
            return Math.Max(0, stat.Base + stat.Additional + stat.Given + stat.Context);
        }

        /// <summary>
        /// Extracts the numeric value from an effect.
        /// EffectDice → Max (best possible roll), EffectInteger → Value, else 0.
        /// </summary>
        private static int GetEffectValue(EffectBase effect)
        {
            if (effect is EffectDice dice)
                return dice.Max;
            if (effect is EffectInteger integer)
                return integer.Value;
            return 0;
        }

        /// <summary>
        /// Detects GM/admin items by checking if any single effect value
        /// far exceeds what the item's level should allow.
        /// Formula: maxEffect > item.Level * StatLevelMultiplier + StatLevelBase
        /// </summary>
        private static bool IsOverpowered(ItemTemplate item)
        {
            if (item.Effects == null || item.Effects.Count == 0)
                return false;

            int threshold = ((int)item.Level + MaxItemLevelBonus) * StatLevelMultiplier + StatLevelBase;

            foreach (var effect in item.Effects)
            {
                if (!UsefulEffects.Contains(effect.EffectId))
                    continue;

                if (GetEffectValue(effect) > threshold)
                    return true;
            }

            return false;
        }

        private static EffectsEnum GetPrimaryStat(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return EffectsEnum.Effect_AddIntelligence;
                case ElementType.Water: return EffectsEnum.Effect_AddChance;
                case ElementType.Air: return EffectsEnum.Effect_AddAgility;
                case ElementType.Earth:
                case ElementType.Neutral:
                default:
                    return EffectsEnum.Effect_AddStrength;
            }
        }

        private static PlayerFields GetPrimaryField(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return PlayerFields.Intelligence;
                case ElementType.Water: return PlayerFields.Chance;
                case ElementType.Air: return PlayerFields.Agility;
                case ElementType.Earth:
                case ElementType.Neutral:
                default:
                    return PlayerFields.Strength;
            }
        }

        private static ElementType ToElement(EffectsEnum effect)
        {
            switch (effect)
            {
                case EffectsEnum.Effect_AddIntelligence: return ElementType.Fire;
                case EffectsEnum.Effect_AddChance: return ElementType.Water;
                case EffectsEnum.Effect_AddAgility: return ElementType.Air;
                case EffectsEnum.Effect_AddStrength:
                default:
                    return ElementType.Earth;
            }
        }

        private sealed class LoadoutCandidate
        {
            public LoadoutCandidate(Dictionary<CharacterInventoryPositionEnum, ItemTemplate> items, double score)
            {
                Items = items ?? new Dictionary<CharacterInventoryPositionEnum, ItemTemplate>();
                Score = score;
                SetItemCount = Items.Values.Count(item => item.ItemSetId > 0);
                AverageLevel = Items.Count == 0 ? 0 : Items.Values.Average(item => (double)item.Level);
            }

            public Dictionary<CharacterInventoryPositionEnum, ItemTemplate> Items
            {
                get;
                private set;
            }

            public double Score
            {
                get;
                private set;
            }

            public int SetItemCount
            {
                get;
                private set;
            }

            public double AverageLevel
            {
                get;
                private set;
            }
        }

        private sealed class LoadoutStats
        {
            public int Primary;
            public int PrimaryFixedDamage;
            public int OffElement;
            public int Vitality;
            public int Ap;
            public int Mp;
            public int Range;
            public int FixedDamage;
            public int Power;
            public int Wisdom;
            public int ItemLevels;

            public bool HasElementAffinity => Primary > 0 || PrimaryFixedDamage > 0;

            public void Add(LoadoutStats other)
            {
                if (other == null)
                    return;

                Primary += other.Primary;
                PrimaryFixedDamage += other.PrimaryFixedDamage;
                OffElement += other.OffElement;
                Vitality += other.Vitality;
                Ap += other.Ap;
                Mp += other.Mp;
                Range += other.Range;
                FixedDamage += other.FixedDamage;
                Power += other.Power;
                Wisdom += other.Wisdom;
                ItemLevels += other.ItemLevels;
            }
        }
    }
}

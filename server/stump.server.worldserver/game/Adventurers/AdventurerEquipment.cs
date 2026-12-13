using System.Collections.Generic;
using System.Linq;
using System.Text;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    /// Virtual equipment container for a adventurer. Holds selected items and applies their
    /// stat bonuses to AdventurerStats.Equiped. Ephemeral — never persisted.
    /// </summary>
    public class AdventurerEquipment
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        // EffectsEnum → PlayerFields mapping for stat application
        // Covers individual item effects AND set (panoplie) bonus effects
        private static readonly Dictionary<EffectsEnum, PlayerFields> EffectToField = new Dictionary<EffectsEnum, PlayerFields>
        {
            // Core stats
            { EffectsEnum.Effect_AddStrength, PlayerFields.Strength },
            { EffectsEnum.Effect_AddIntelligence, PlayerFields.Intelligence },
            { EffectsEnum.Effect_AddChance, PlayerFields.Chance },
            { EffectsEnum.Effect_AddAgility, PlayerFields.Agility },
            { EffectsEnum.Effect_AddVitality, PlayerFields.Vitality },
            { EffectsEnum.Effect_AddWisdom, PlayerFields.Wisdom },
            { EffectsEnum.Effect_AddAP_111, PlayerFields.AP },
            { EffectsEnum.Effect_AddMP, PlayerFields.MP },
            { EffectsEnum.Effect_AddMP_128, PlayerFields.MP },

            // Range
            { EffectsEnum.Effect_AddRange, PlayerFields.Range },
            { EffectsEnum.Effect_AddRange_136, PlayerFields.Range },

            // Damage bonuses
            { EffectsEnum.Effect_AddDamageBonus, PlayerFields.DamageBonus },
            { EffectsEnum.Effect_AddDamageBonus_121, PlayerFields.DamageBonus },
            { EffectsEnum.Effect_AddDamageBonusPercent, PlayerFields.DamageBonusPercent },
            { EffectsEnum.Effect_AddWeaponDamageBonus, PlayerFields.WeaponDamageBonus },
            { EffectsEnum.Effect_AddHealBonus, PlayerFields.HealBonus },
            { EffectsEnum.Effect_AddTrapBonus, PlayerFields.TrapBonus },
            { EffectsEnum.Effect_AddTrapBonusPercent, PlayerFields.TrapBonusPercent },

            // Critical hits
            { EffectsEnum.Effect_AddCriticalHit, PlayerFields.CriticalHit },
            { EffectsEnum.Effect_AddCriticalMiss, PlayerFields.CriticalMiss },

            // Elemental damage bonuses
            { EffectsEnum.Effect_AddNeutralDamageBonus, PlayerFields.NeutralDamageBonus },
            { EffectsEnum.Effect_AddEarthDamageBonus, PlayerFields.EarthDamageBonus },
            { EffectsEnum.Effect_AddWaterDamageBonus, PlayerFields.WaterDamageBonus },
            { EffectsEnum.Effect_AddAirDamageBonus, PlayerFields.AirDamageBonus },
            { EffectsEnum.Effect_AddFireDamageBonus, PlayerFields.FireDamageBonus },

            // Special damage bonuses
            { EffectsEnum.Effect_AddPushDamageBonus, PlayerFields.PushDamageBonus },
            { EffectsEnum.Effect_AddCriticalDamageBonus, PlayerFields.CriticalDamageBonus },
            { EffectsEnum.Effect_SpellDamageBonusPercent, PlayerFields.SpellDamageBonus },

            // Percent damage modifiers
            { EffectsEnum.Effect_MeeleDamageDonePercent, PlayerFields.MeleeDamageDonePercent },
            { EffectsEnum.Effect_RangedDamageDonePercent, PlayerFields.RangedDamageDonePercent },
            { EffectsEnum.Effect_WeaponDamageDonePercent, PlayerFields.WeaponDamageDonePercent },

            // Resistance percent
            { EffectsEnum.Effect_AddNeutralResistPercent, PlayerFields.NeutralResistPercent },
            { EffectsEnum.Effect_AddEarthResistPercent, PlayerFields.EarthResistPercent },
            { EffectsEnum.Effect_AddWaterResistPercent, PlayerFields.WaterResistPercent },
            { EffectsEnum.Effect_AddAirResistPercent, PlayerFields.AirResistPercent },
            { EffectsEnum.Effect_AddFireResistPercent, PlayerFields.FireResistPercent },

            // Fixed resistance (reduction)
            { EffectsEnum.Effect_AddNeutralElementReduction, PlayerFields.NeutralElementReduction },
            { EffectsEnum.Effect_AddEarthElementReduction, PlayerFields.EarthElementReduction },
            { EffectsEnum.Effect_AddWaterElementReduction, PlayerFields.WaterElementReduction },
            { EffectsEnum.Effect_AddAirElementReduction, PlayerFields.AirElementReduction },
            { EffectsEnum.Effect_AddFireElementReduction, PlayerFields.FireElementReduction },

            // PvP resistance percent
            { EffectsEnum.Effect_AddPvpNeutralResistPercent, PlayerFields.PvpNeutralResistPercent },
            { EffectsEnum.Effect_AddPvpEarthResistPercent, PlayerFields.PvpEarthResistPercent },
            { EffectsEnum.Effect_AddPvpWaterResistPercent, PlayerFields.PvpWaterResistPercent },
            { EffectsEnum.Effect_AddPvpAirResistPercent, PlayerFields.PvpAirResistPercent },
            { EffectsEnum.Effect_AddPvpFireResistPercent, PlayerFields.PvpFireResistPercent },

            // Dodge and tackle
            { EffectsEnum.Effect_AddDodgeAPProbability, PlayerFields.DodgeAPProbability },
            { EffectsEnum.Effect_AddDodgeMPProbability, PlayerFields.DodgeMPProbability },
            { EffectsEnum.Effect_AddAPAttack, PlayerFields.APAttack },
            { EffectsEnum.Effect_AddMPAttack, PlayerFields.MPAttack },

            // Misc
            { EffectsEnum.Effect_AddSummonLimit, PlayerFields.SummonLimit },
            { EffectsEnum.Effect_AddDamageReflection, PlayerFields.DamageReflection },
            { EffectsEnum.Effect_AddDamageReflection_220, PlayerFields.DamageReflection },
            { EffectsEnum.Effect_AddGlobalDamageReduction, PlayerFields.GlobalDamageReduction },
            { EffectsEnum.Effect_AddGlobalDamageReduction_105, PlayerFields.GlobalDamageReduction },
            { EffectsEnum.Effect_AddPhysicalDamage_137, PlayerFields.PhysicalDamage },
            { EffectsEnum.Effect_AddMagicDamageReduction, PlayerFields.MagicDamageReduction },
            { EffectsEnum.Effect_AddPhysicalDamageReduction, PlayerFields.PhysicalDamageReduction },
            { EffectsEnum.Effect_AddErosion, PlayerFields.Erosion },
        };

        public EffectsEnum PrimaryElement { get; private set; }
        public Dictionary<CharacterInventoryPositionEnum, ItemTemplate> Items { get; private set; }

        public AdventurerEquipment(EffectsEnum primaryElement, Dictionary<CharacterInventoryPositionEnum, ItemTemplate> items)
        {
            PrimaryElement = primaryElement;
            Items = items ?? new Dictionary<CharacterInventoryPositionEnum, ItemTemplate>();
        }

        /// <summary>
        /// Applies all item effects to the adventurer's StatsFields.Equiped properties,
        /// then detects and applies set (panoplie) bonuses for items sharing the same ItemSetId.
        /// CRITICAL: Only modifies .Equiped — never .Base, .Additional, .Given.
        /// </summary>
        public void ApplyStats(StatsFields stats)
        {
            if (stats == null)
            {
                logger.Warn("AdventurerEquipment.ApplyStats: null stats, skipping");
                return;
            }

            int totalApplied = 0;

            foreach (var kvp in Items)
            {
                var item = kvp.Value;
                if (item.Effects == null)
                    continue;

                foreach (var effect in item.Effects)
                {
                    var effectValue = GetEffectValue(effect);
                    if (effectValue <= 0)
                        continue;

                    PlayerFields field;
                    if (!EffectToField.TryGetValue(effect.EffectId, out field))
                        continue;

                    if (!stats.Fields.ContainsKey(field))
                        continue;

                    stats[field].Equiped += effectValue;
                    totalApplied++;
                }
            }

            int setBonusCount = ApplySetBonuses(stats);
            logger.Debug($"AdventurerEquipment.ApplyStats: applied {totalApplied} stat bonuses from {Items.Count} items, plus {setBonusCount} set bonus effects");
        }

        /// <summary>
        /// Detects item sets among equipped items and applies their bonus effects
        /// to the Equiped layer. Requires at least 2 items from the same set.
        /// </summary>
        private int ApplySetBonuses(StatsFields stats)
        {
            if (Items == null || Items.Count == 0)
                return 0;

            var setGroups = Items.Values
                .Where(item => item.ItemSetId > 0 && item.ItemSet != null)
                .GroupBy(item => item.ItemSetId)
                .ToList();

            int totalApplied = 0;

            foreach (var group in setGroups)
            {
                int count = group.Count();
                if (count < 2)
                    continue;

                var itemSet = group.First().ItemSet;
                if (itemSet == null)
                    continue;

                var bonusEffects = itemSet.GetEffects(count);
                if (bonusEffects == null || bonusEffects.Length == 0)
                    continue;

                foreach (var effect in bonusEffects)
                {
                    var effectValue = GetEffectValue(effect);
                    if (effectValue <= 0)
                        continue;

                    PlayerFields field;
                    if (!EffectToField.TryGetValue(effect.EffectId, out field))
                        continue;

                    if (!stats.Fields.ContainsKey(field))
                        continue;

                    stats[field].Equiped += effectValue;
                    totalApplied++;
                }

                logger.Debug($"AdventurerEquipment: applied set bonus from '{itemSet.Name}' ({count} items, {bonusEffects.Length} effects)");
            }

            return totalApplied;
        }

        public string GetSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Element: {AdventurerElementAnalyzer.GetElementName(PrimaryElement)}, Items: {Items.Count}");

            foreach (var kvp in Items)
            {
                var slotName = GetSlotName(kvp.Key);
                var item = kvp.Value;
                var statSummary = GetItemStatSummary(item);
                var score = AdventurerEquipmentSelector.ScoreItem(item, PrimaryElement);
                sb.AppendLine($"  {slotName}: [{item.Id}] {item.Name} ({statSummary}) — Score: {score:F0}");
            }

            // Set bonus summary
            var setGroups = Items.Values
                .Where(item => item.ItemSetId > 0 && item.ItemSet != null)
                .GroupBy(item => item.ItemSetId)
                .ToList();

            if (setGroups.Any())
            {
                sb.AppendLine("  --- Set Bonuses ---");
                foreach (var group in setGroups)
                {
                    var itemSet = group.First().ItemSet;
                    int count = group.Count();
                    if (count < 2) continue;

                    var bonusEffects = itemSet.GetEffects(count);
                    sb.AppendLine($"  {itemSet.Name} ({count}/{itemSet.Items.Length} items)");

                    if (bonusEffects != null && bonusEffects.Length > 0)
                    {
                        foreach (var effect in bonusEffects)
                        {
                            var val = GetEffectValue(effect);
                            if (val <= 0) continue;

                            string statName;
                            if (EffectToField.ContainsKey(effect.EffectId))
                                statName = EffectToField[effect.EffectId].ToString();
                            else
                                statName = effect.EffectId.ToString();

                            sb.AppendLine($"    +{val} {statName}");
                        }
                    }
                }
            }

            return sb.ToString();
        }

        private static int GetEffectValue(EffectBase effect)
        {
            if (effect is EffectDice dice)
                return dice.Max;
            if (effect is EffectInteger integer)
                return integer.Value;
            return 0;
        }

        private static string GetItemStatSummary(ItemTemplate item)
        {
            if (item.Effects == null || !item.Effects.Any())
                return "no effects";

            var parts = new List<string>();
            foreach (var effect in item.Effects)
            {
                var val = GetEffectValue(effect);
                if (val <= 0) continue;

                string statName;
                switch (effect.EffectId)
                {
                    case EffectsEnum.Effect_AddStrength: statName = "Str"; break;
                    case EffectsEnum.Effect_AddIntelligence: statName = "Int"; break;
                    case EffectsEnum.Effect_AddChance: statName = "Cha"; break;
                    case EffectsEnum.Effect_AddAgility: statName = "Agi"; break;
                    case EffectsEnum.Effect_AddVitality: statName = "Vit"; break;
                    case EffectsEnum.Effect_AddWisdom: statName = "Wis"; break;
                    case EffectsEnum.Effect_AddAP_111: statName = "AP"; break;
                    case EffectsEnum.Effect_AddMP: statName = "MP"; break;
                    default: continue;
                }
                parts.Add($"+{val} {statName}");
            }

            return parts.Any() ? string.Join(", ", parts) : "no relevant stats";
        }

        private static string GetSlotName(CharacterInventoryPositionEnum slot)
        {
            switch (slot)
            {
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT: return "Hat";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE: return "Cape";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET: return "Amulet";
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT: return "Ring (L)";
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT: return "Ring (R)";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT: return "Belt";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS: return "Boots";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON: return "Weapon";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD: return "Shield";
                default: return slot.ToString();
            }
        }
    }
}

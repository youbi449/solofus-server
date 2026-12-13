using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Enums.Custom;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.BidHouse;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Jobs;

namespace Stump.Server.WorldServer.Game.Items.ServerMarket
{
    public static class ServerMarketQuoteService
    {
        private static readonly HashSet<ItemSuperTypeEnum> EquipmentSuperTypes = new HashSet<ItemSuperTypeEnum>
        {
            ItemSuperTypeEnum.SUPERTYPE_AMULET,
            ItemSuperTypeEnum.SUPERTYPE_WEAPON,
            ItemSuperTypeEnum.SUPERTYPE_RING,
            ItemSuperTypeEnum.SUPERTYPE_BELT,
            ItemSuperTypeEnum.SUPERTYPE_BOOTS,
            ItemSuperTypeEnum.SUPERTYPE_SHIELD,
            ItemSuperTypeEnum.SUPERTYPE_WEAPON_8,
            ItemSuperTypeEnum.SUPERTYPE_HAT,
            ItemSuperTypeEnum.SUPERTYPE_CAPE,
            ItemSuperTypeEnum.SUPERTYPE_PET,
            ItemSuperTypeEnum.SUPERTYPE_DOFUS
        };

        public static bool TryGetServerBuyOffer(BidHouseItem listing, out long unitOffer, out string reason)
        {
            unitOffer = 0;
            reason = null;

            if (listing?.Template?.Type == null || listing.Stack == 0)
                return false;

            return TryGetServerBuyOffer(listing.Template, listing.Effects, listing.Stack, true, out unitOffer, out reason);
        }

        public static bool TryGetServerBuyOffer(BasePlayerItem item, int quantity, out long unitOffer, out string reason)
        {
            unitOffer = 0;
            reason = null;

            if (item?.Template?.Type == null || quantity <= 0)
                return false;

            return TryGetServerBuyOffer(item.Template, item.Effects, (uint)quantity, false, out unitOffer, out reason);
        }

        private static bool TryGetServerBuyOffer(ItemTemplate template, IEnumerable<EffectBase> effects, uint stack,
            bool enforceStockCapacity, out long unitOffer, out string reason)
        {
            unitOffer = 0;
            reason = null;

            var stock = ServerMarketManager.Instance.GetStock(template.Id);
            var isEquipment = IsEquipmentTemplate(template);
            if (stock != null && !isEquipment && ServerMarketManager.Instance.IsAllowedServerMarketTemplate(template))
            {
                if (!stock.SellEnabled)
                    return false;

                if (enforceStockCapacity && stock.CurrentStock + stack > stock.MaxStock)
                    return false;

                unitOffer = ServerMarketPricing.ComputeBuyPrice(stock, template);
                reason = "stock-market";
                return unitOffer > 0;
            }

            if (!isEquipment)
                return false;

            unitOffer = ComputeEquipmentBuyPrice(template, effects);
            reason = "equipment-craft-and-jets";
            return unitOffer > 0;
        }

        public static bool TryGetIndicativeServerBuyPrice(int itemId, out long unitPrice)
        {
            if (!TryGetHiddenServerBuyReferencePrice(itemId, out var hiddenReferencePrice))
            {
                unitPrice = 0;
                return false;
            }

            unitPrice = ServerMarketPricing.ComputeHintLowerPrice(hiddenReferencePrice);
            return unitPrice > 0;
        }

        public static bool TryGetHiddenServerBuyReferencePrice(int itemId, out long unitPrice)
        {
            unitPrice = 0;

            var template = ItemManager.Instance.TryGetTemplate(itemId);
            if (template?.Type == null)
                return false;

            var stock = ServerMarketManager.Instance.GetStock(template.Id);
            var isEquipment = IsEquipmentTemplate(template);
            if (stock != null && !isEquipment && ServerMarketManager.Instance.IsAllowedServerMarketTemplate(template))
            {
                if (!stock.SellEnabled)
                    return false;

                unitPrice = ServerMarketPricing.ComputeBuyPrice(stock, template);
                return unitPrice > 0;
            }

            if (!isEquipment)
                return false;

            unitPrice = ComputeEquipmentBuyPrice(template, template.Effects);
            return unitPrice > 0;
        }

        public static bool IsEquipmentTemplate(ItemTemplate template)
        {
            return template?.Type != null && EquipmentSuperTypes.Contains(template.Type.SuperType);
        }

        public static List<ulong> GetIndicativeServerBuyLotPrices(int itemId)
        {
            if (!TryGetIndicativeServerBuyPrice(itemId, out var unitPrice))
                return BidHouseManager.Quantities.Select(_ => 0UL).ToList();

            return BidHouseManager.Quantities
                .Select(quantity => (ulong)Math.Max(1, unitPrice * quantity))
                .ToList();
        }

        public static long ComputeEquipmentBuyPrice(ItemTemplate template, IEnumerable<EffectBase> effects)
        {
            if (template?.Type == null)
                return 0;

            long craftValue = ComputeCraftIngredientValue(template);
            long fallbackValue = ComputeFallbackEquipmentValue(template);
            long baseValue = Math.Max(craftValue, fallbackValue);
            if (baseValue <= 0)
                return 0;

            double quality = ComputeEffectQualityMultiplier(template, effects);
            double slotMultiplier = GetSlotMultiplier(template.Type.SuperType);
            long quote = (long)(baseValue * slotMultiplier * quality);

            long floor = (long)(fallbackValue * 0.70);
            long ceiling = (long)(Math.Max(baseValue, fallbackValue) * 1.35);

            return Math.Max(1, Math.Min(Math.Max(quote, floor), ceiling));
        }

        private static long ComputeCraftIngredientValue(ItemTemplate template)
        {
            if (JobManager.Instance == null || JobManager.Instance.Recipes == null)
                return 0;

            if (!JobManager.Instance.Recipes.TryGetValue(template.Id, out var recipe) || recipe == null)
                return 0;

            if (recipe.IngredientIds == null || recipe.Quantities == null || recipe.IngredientIds.Length == 0)
                return 0;

            long total = 0;
            for (var i = 0; i < recipe.IngredientIds.Length && i < recipe.Quantities.Length; i++)
            {
                var ingredient = recipe.Ingredients[i];
                if (ingredient == null)
                    continue;

                var quantity = (long)recipe.Quantities[i];
                total += ComputeIngredientUnitValue(ingredient) * quantity;
            }

            if (total <= 0)
                return 0;

            var complexityBonus = 1.0 + Math.Min(recipe.IngredientIds.Length, 8) * 0.025;
            return (long)(total * complexityBonus);
        }

        private static long ComputeIngredientUnitValue(ItemTemplate ingredient)
        {
            var stock = ServerMarketManager.Instance.GetStock(ingredient.Id);
            if (stock != null)
            {
                var serverBuy = ServerMarketPricing.ComputeBuyPrice(stock, ingredient);
                var reference = ServerMarketPricing.ComputeReferenceBuyPrice(ingredient, stock);
                return Math.Max(1, Math.Max(serverBuy, reference));
            }

            var price = ingredient.Price > 0 ? ingredient.Price : 10;
            var levelMultiplier = 1.0 + ingredient.Level / 200.0;
            return Math.Max(1, (long)(price * levelMultiplier));
        }

        private static long ComputeFallbackEquipmentValue(ItemTemplate template)
        {
            var price = template.Price > 0 ? template.Price : 10;
            var level = Math.Max(1, template.Level);
            var levelMultiplier = 1.0 + level / 70.0;
            return Math.Max(1, (long)(price * levelMultiplier));
        }

        private static double ComputeEffectQualityMultiplier(ItemTemplate template, IEnumerable<EffectBase> effects)
        {
            var relativeQuality = ComputeRelativeEffectQuality(template, effects);
            if (relativeQuality.HasValue)
                return 0.72 + relativeQuality.Value * 0.58;

            var score = effects == null ? 0 : effects.Sum(GetEffectScore);
            var expected = Math.Max(25.0, Math.Max(1, template.Level) * 2.2);

            var ratio = score / expected;
            if (ratio < 0.40)
                return 0.75;
            if (ratio < 0.75)
                return 0.90;
            if (ratio < 1.20)
                return 1.00;
            if (ratio < 1.80)
                return 1.12;

            return 1.22;
        }

        private static double? ComputeRelativeEffectQuality(ItemTemplate template, IEnumerable<EffectBase> effects)
        {
            if (template == null || template.Effects == null || effects == null)
                return null;

            var generatedByEffect = effects
                .GroupBy(effect => effect.Id)
                .ToDictionary(group => group.Key, group => new Queue<EffectBase>(group));

            double weightedQuality = 0;
            double totalWeight = 0;

            foreach (var templateEffect in template.Effects)
            {
                var templateDice = templateEffect as EffectDice;
                if (templateDice == null || templateDice.Max <= templateDice.Min)
                    continue;

                if (!generatedByEffect.TryGetValue(templateEffect.Id, out var generatedQueue) || generatedQueue.Count == 0)
                    continue;

                var generatedEffect = generatedQueue.Dequeue();
                var actualValue = GetEffectValue(generatedEffect);
                var minimum = templateDice.Min;
                var maximum = templateDice.Max;
                var ratio = (actualValue - minimum) / (double)(maximum - minimum);

                if (templateEffect.Template != null && templateEffect.Template.Operator == "-")
                    ratio = 1.0 - ratio;

                var weight = Math.Max(1.0, GetEffectWeight(templateEffect));
                weightedQuality += Clamp(ratio, 0.0, 1.0) * weight;
                totalWeight += weight;
            }

            if (totalWeight <= 0)
                return null;

            return Clamp(weightedQuality / totalWeight, 0.0, 1.0);
        }

        private static double GetEffectWeight(EffectBase effect)
        {
            var score = GetEffectScore(effect);
            if (score > 0)
                return score;

            return Math.Max(1, Math.Abs(GetEffectValue(effect)));
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            if (value < minimum)
                return minimum;

            if (value > maximum)
                return maximum;

            return value;
        }

        private static double GetEffectScore(EffectBase effect)
        {
            var value = Math.Max(0, GetEffectValue(effect));
            if (value <= 0)
                return 0;

            switch ((EffectsEnum)effect.Id)
            {
                case EffectsEnum.Effect_AddAP_111:
                    return value * 140;
                case EffectsEnum.Effect_AddMP:
                case EffectsEnum.Effect_AddMP_128:
                    return value * 125;
                case EffectsEnum.Effect_AddRange:
                case EffectsEnum.Effect_AddRange_136:
                    return value * 75;
                case EffectsEnum.Effect_AddSummonLimit:
                    return value * 45;
                case EffectsEnum.Effect_AddCriticalHit:
                    return value * 12;
                case EffectsEnum.Effect_AddDamageBonus:
                case EffectsEnum.Effect_AddDamageBonus_121:
                case EffectsEnum.Effect_AddPhysicalDamage_137:
                case EffectsEnum.Effect_AddPhysicalDamage_142:
                case EffectsEnum.Effect_AddEarthDamageBonus:
                case EffectsEnum.Effect_AddFireDamageBonus:
                case EffectsEnum.Effect_AddWaterDamageBonus:
                case EffectsEnum.Effect_AddAirDamageBonus:
                case EffectsEnum.Effect_AddNeutralDamageBonus:
                    return value * 7;
                case EffectsEnum.Effect_AddVitality:
                    return value * 0.35;
                case EffectsEnum.Effect_AddStrength:
                case EffectsEnum.Effect_AddAgility:
                case EffectsEnum.Effect_AddChance:
                case EffectsEnum.Effect_AddIntelligence:
                case EffectsEnum.Effect_AddWisdom:
                    return value * 1.2;
                case EffectsEnum.Effect_AddProspecting:
                case EffectsEnum.Effect_AddLock:
                case EffectsEnum.Effect_AddDodge:
                    return value * 1.0;
                case EffectsEnum.Effect_IncreaseDamage_138:
                case EffectsEnum.Effect_IncreaseDamage_1054:
                case EffectsEnum.Effect_AddDamageBonusPercent:
                case EffectsEnum.Effect_IncreaseFinalDamages:
                case EffectsEnum.Effect_MeeleDamageDonePercent:
                case EffectsEnum.Effect_RangedDamageDonePercent:
                case EffectsEnum.Effect_WeaponDamageDonePercent:
                case EffectsEnum.Effect_SpellDamageBonusPercent:
                    return value * 4;
                case EffectsEnum.Effect_AddEarthResistPercent:
                case EffectsEnum.Effect_AddWaterResistPercent:
                case EffectsEnum.Effect_AddAirResistPercent:
                case EffectsEnum.Effect_AddFireResistPercent:
                case EffectsEnum.Effect_AddNeutralResistPercent:
                    return value * 4;
                case EffectsEnum.Effect_AddEarthElementReduction:
                case EffectsEnum.Effect_AddWaterElementReduction:
                case EffectsEnum.Effect_AddAirElementReduction:
                case EffectsEnum.Effect_AddFireElementReduction:
                case EffectsEnum.Effect_AddNeutralElementReduction:
                case EffectsEnum.Effect_AddGlobalDamageReduction:
                case EffectsEnum.Effect_AddMagicDamageReduction:
                case EffectsEnum.Effect_AddPhysicalDamageReduction:
                    return value * 2.5;
                case EffectsEnum.Effect_AddHealBonus:
                case EffectsEnum.Effect_AddPushDamageBonus:
                case EffectsEnum.Effect_AddPushDamageReduction:
                case EffectsEnum.Effect_AddCriticalDamageBonus:
                case EffectsEnum.Effect_AddCriticalDamageReduction:
                    return value * 3;
                default:
                    return 0;
            }
        }

        private static int GetEffectValue(EffectBase effect)
        {
            var dice = effect as EffectDice;
            if (dice != null)
                return dice.Max;

            var integer = effect as EffectInteger;
            return integer != null ? integer.Value : 0;
        }

        private static double GetSlotMultiplier(ItemSuperTypeEnum superType)
        {
            switch (superType)
            {
                case ItemSuperTypeEnum.SUPERTYPE_WEAPON:
                case ItemSuperTypeEnum.SUPERTYPE_WEAPON_8:
                    return 1.08;
                case ItemSuperTypeEnum.SUPERTYPE_DOFUS:
                    return 1.15;
                case ItemSuperTypeEnum.SUPERTYPE_SHIELD:
                    return 1.02;
                default:
                    return 1.0;
            }
        }
    }
}

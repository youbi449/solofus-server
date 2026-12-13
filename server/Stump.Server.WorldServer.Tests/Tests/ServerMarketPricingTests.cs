using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.ServerMarket;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items.ServerMarket;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class ServerMarketPricingTests
    {
        private static ItemTemplate MakeTemplate(uint level, double price = 100)
            => new ItemTemplate { Level = level, Price = price };

        private static ItemTemplate MakeResourceTemplate(uint level, double price = 1)
        {
            var template = new ItemTemplate
            {
                Level = level,
                Price = price,
                TypeId = 15
            };

            typeof(ItemTemplate)
                .GetField("m_type", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(template, new ItemTypeRecord
                {
                    Id = 15,
                    SuperTypeId = (uint)ItemSuperTypeEnum.SUPERTYPE_RESOURCES
                });

            return template;
        }

        private static ItemTemplate MakeTypedTemplate(int itemId, uint typeId = 15)
        {
            var template = new ItemTemplate
            {
                Id = itemId,
                Level = 1,
                Price = 1,
                TypeId = typeId
            };

            typeof(ItemTemplate)
                .GetField("m_type", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(template, new ItemTypeRecord
                {
                    Id = (int)typeId,
                    SuperTypeId = (uint)ItemSuperTypeEnum.SUPERTYPE_RESOURCES
                });

            return template;
        }

        private static ItemTemplate MakeDungeonKeyTemplate(uint level, double price = 100)
        {
            var template = new ItemTemplate
            {
                Level = level,
                Price = price,
                TypeId = (uint)ItemTypeEnum.CLEF
            };

            typeof(ItemTemplate)
                .GetField("m_type", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(template, new ItemTypeRecord
                {
                    Id = (int)ItemTypeEnum.CLEF,
                    SuperTypeId = (uint)ItemSuperTypeEnum.SUPERTYPE_UNKNOWN_6
                });

            return template;
        }

        private static ItemTemplate MakeRuneTemplate(uint level, string name = null, double price = 10)
        {
            var template = new ItemTemplate
            {
                Level = level,
                Price = price,
                TypeId = (uint)ItemTypeEnum.RUNE_DE_FORGEMAGIE
            };

            typeof(ItemTemplate)
                .GetField("m_type", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(template, new ItemTypeRecord
                {
                    Id = (int)ItemTypeEnum.RUNE_DE_FORGEMAGIE,
                    SuperTypeId = (uint)ItemSuperTypeEnum.SUPERTYPE_RESOURCES
                });

            if (!string.IsNullOrEmpty(name))
            {
                typeof(ItemTemplate)
                    .GetField("m_name", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(template, name);
            }

            return template;
        }

        private static ServerMarketStockRecord MakeStock(long current, long target, long max,
            long baseBuy = 0, long baseSell = 0)
            => new ServerMarketStockRecord
            {
                CurrentStock = current,
                TargetStock = target,
                MaxStock = max,
                BaseBuyPrice = baseBuy,
                BaseSellPrice = baseSell,
                BuyEnabled = true,
                SellEnabled = true,
                DailyBuyLimit = 0,
                DailySellLimit = 500
            };

        [Fact]
        public void IsServerMarketTemplate_TitleGrantEffect_ReturnsFalse()
        {
            var template = MakeTypedTemplate(17527);
            template.Effects = new List<EffectBase>
            {
                new EffectInteger(EffectsEnum.Effect_AddTitle, 202)
            };

            Assert.True(ServerMarketManager.IsTitleGrantingTemplate(template));
            Assert.False(ServerMarketManager.IsServerMarketTemplate(template));
        }

        [Theory]
        [InlineData(10275)]
        [InlineData(13023)]
        [InlineData(13026)]
        [InlineData(13032)]
        [InlineData(15236)]
        public void IsServerMarketTemplate_HardcodedTitleGrantItem_ReturnsFalse(int itemId)
        {
            var template = MakeTypedTemplate(itemId);

            Assert.True(ServerMarketManager.IsTitleGrantingTemplate(template));
            Assert.False(ServerMarketManager.IsServerMarketTemplate(template));
        }

        // ── StockRatio ──────────────────────────────────────────────────────────

        [Fact]
        public void StockRatio_CurrentEqualsTarget_ReturnsOne()
        {
            var stock = MakeStock(1000, 1000, 2000);
            Assert.Equal(1.0, ServerMarketPricing.StockRatio(stock), 9);
        }

        [Fact]
        public void StockRatio_ZeroStock_ReturnsZero()
        {
            var stock = MakeStock(0, 1000, 2000);
            Assert.Equal(0.0, ServerMarketPricing.StockRatio(stock), 9);
        }

        [Fact]
        public void StockRatio_NullOrZeroTarget_ReturnsFallback()
        {
            Assert.Equal(0.5, ServerMarketPricing.StockRatio(null), 9);
            Assert.Equal(0.5, ServerMarketPricing.StockRatio(MakeStock(100, 0, 200)), 9);
        }

        // ── ComputeBuyPrice ─────────────────────────────────────────────────────

        [Theory]
        [InlineData(2000, 1000, 2000, 0.0)]   // saturated (current >= max) → 0
        [InlineData(1500, 1000, 2000, 0.20)]  // ratio 1.5 → 0.20
        [InlineData(1000, 1000, 2000, 0.40)]  // ratio 1.0 → 0.40
        [InlineData(500,  1000, 2000, 0.60)]  // ratio 0.5 → 0.60
        [InlineData(250,  1000, 2000, 0.75)]  // ratio 0.25 → 0.75
        [InlineData(100,  1000, 2000, 0.90)]  // ratio 0.1 → 0.90 (low stock)
        public void ComputeBuyPrice_StockRatioThresholds(long current, long target, long max, double expectedMultiplier)
        {
            var template = MakeTemplate(50, 100);
            var stock = MakeStock(current, target, max, baseBuy: 200);

            long result = ServerMarketPricing.ComputeBuyPrice(stock, template);
            long expected = (long)(200 * expectedMultiplier);

            Assert.Equal(expected, result);
        }

        [Fact]
        public void ComputeBuyPrice_Saturated_ReturnsZero()
        {
            var template = MakeTemplate(50, 100);
            var stock = MakeStock(current: 2000, target: 1000, max: 2000, baseBuy: 1000);

            Assert.Equal(0L, ServerMarketPricing.ComputeBuyPrice(stock, template));
        }

        [Fact]
        public void ComputeBuyPrice_LowValueUnsaturatedResource_ReturnsMinimumOneKama()
        {
            var template = MakeTemplate(1, 1);
            var stock = MakeStock(current: 5000, target: 5000, max: 10000, baseBuy: 1);

            Assert.Equal(1L, ServerMarketPricing.ComputeBuyPrice(stock, template));
        }

        [Fact]
        public void ComputeBuyPrice_LowValueResource_UsesEconomicFloor()
        {
            var template = MakeResourceTemplate(1, 1);
            var stock = MakeStock(current: 5000, target: 5000, max: 10000, baseBuy: 1);

            Assert.Equal(46L, ServerMarketPricing.ComputeBuyPrice(stock, template));
        }

        // ── ComputeSellPrice ────────────────────────────────────────────────────

        [Theory]
        [InlineData(100,  1000, 2000, 2.50)]  // ratio 0.10 < 0.25
        [InlineData(400,  1000, 2000, 2.00)]  // ratio 0.40 < 0.50
        [InlineData(750,  1000, 2000, 1.50)]  // ratio 0.75 < 1.00
        [InlineData(1200, 1000, 2000, 1.20)]  // ratio 1.20 < 1.50
        [InlineData(1600, 1000, 2000, 1.00)]  // ratio 1.60 >= 1.50
        public void ComputeSellPrice_StockRatioThresholds(long current, long target, long max, double expectedMultiplier)
        {
            var template = MakeTemplate(50);
            var stock = MakeStock(current, target, max, baseBuy: 100, baseSell: 200);

            long result = ServerMarketPricing.ComputeSellPrice(stock, template);
            long referenceSell = ServerMarketPricing.ComputeReferenceSellPrice(template, stock);
            long expected = (long)(referenceSell * expectedMultiplier * ServerMarketPricing.LastResortSellMarkup);

            Assert.True(result >= expected - 1 && result <= expected + 1,
                $"Expected ~{expected} got {result}");
        }

        [Fact]
        public void ComputeSellPrice_AppliesLastResortMarkup()
        {
            var template = MakeTemplate(50);
            var stock = MakeStock(1600, 1000, 2000, baseBuy: 100, baseSell: 200);

            long result = ServerMarketPricing.ComputeSellPrice(stock, template);

            Assert.Equal(1250L, result);
        }

        [Fact]
        public void ComputeSellPrice_EnforcesMinimumSpread()
        {
            // stock is high → sell multiplier = 1.0, buy multiplier = 0.20
            // buyPrice = 200 * 0.20 = 40, minSpread = 40 * 1.25 = 50
            // sellPrice at 1.0 × 200 = 200, so spread is fine here
            // Use extreme case: baseSellPrice very low to trigger the floor
            var template = MakeTemplate(50);
            var stock = MakeStock(1500, 1000, 2000, baseBuy: 1000, baseSell: 1);  // baseSell=1 forces spread

            long buyPrice = ServerMarketPricing.ComputeBuyPrice(stock, template);
            long sellPrice = ServerMarketPricing.ComputeSellPrice(stock, template);

            Assert.True(sellPrice >= (long)(buyPrice * 1.25),
                $"Spread violated: sell={sellPrice} buy={buyPrice} min={buyPrice * 1.25}");
        }

        [Fact]
        public void ComputeSellPrice_MinimumOneKama()
        {
            var template = MakeTemplate(50, 0);
            var stock = MakeStock(1000, 1000, 2000, baseBuy: 0, baseSell: 0);

            long sellPrice = ServerMarketPricing.ComputeSellPrice(stock, template);

            Assert.True(sellPrice >= 1, $"Sell price must be at least 1, got {sellPrice}");
        }

        [Fact]
        public void ComputeHintLowerPrice_ReturnsLowerRoundedBound()
        {
            Assert.Equal(225L, ServerMarketPricing.ComputeHintLowerPrice(300));
            Assert.Equal(750L, ServerMarketPricing.ComputeHintLowerPrice(1000));
            Assert.Equal(7500L, ServerMarketPricing.ComputeHintLowerPrice(10000));
        }

        [Fact]
        public void ComputePlayerListingAcceptanceChance_ExactPriceIsHighButNotGuaranteed()
        {
            var chance = ServerMarketPricing.ComputePlayerListingAcceptanceChance(300, 300);

            Assert.Equal(ServerMarketPricing.MaxPlayerListingAcceptanceChance, chance, 9);
            Assert.True(chance < 1.0);
        }

        [Fact]
        public void ComputePlayerListingAcceptanceChance_TooLowOrTooHighDropsChance()
        {
            var exact = ServerMarketPricing.ComputePlayerListingAcceptanceChance(300, 300);
            var low = ServerMarketPricing.ComputePlayerListingAcceptanceChance(100, 300);
            var veryLow = ServerMarketPricing.ComputePlayerListingAcceptanceChance(1, 300);
            var high = ServerMarketPricing.ComputePlayerListingAcceptanceChance(900, 300);

            Assert.True(low < exact);
            Assert.True(veryLow < low);
            Assert.True(high < exact);
        }

        [Fact]
        public void ComputePlayerListingAcceptanceChance_UsesLotTotalRatio()
        {
            var singleLot = ServerMarketPricing.ComputePlayerListingAcceptanceChance(300, 300);
            var hundredLot = ServerMarketPricing.ComputePlayerListingAcceptanceChance(30000, 30000);
            var overpricedHundredLot = ServerMarketPricing.ComputePlayerListingAcceptanceChance(60000, 30000);

            Assert.Equal(singleLot, hundredLot, 9);
            Assert.True(overpricedHundredLot < hundredLot);
        }

        // ── Seed price fallback (BaseBuyPrice == 0) ──────────────────────────────

        [Fact]
        public void ComputeReferenceBuyPrice_FallsBackToTemplatePrice()
        {
            var template = MakeTemplate(level: 100, price: 500);
            long result = ServerMarketPricing.ComputeReferenceBuyPrice(template, null);

            // 500 * (1 + 100/200) = 500 * 1.5 = 750
            Assert.Equal(750L, result);
        }

        [Fact]
        public void ComputeReferenceBuyPrice_UsesBaseBuyPriceWhenSet()
        {
            var template = MakeTemplate(100, 500);
            var stock = MakeStock(1000, 1000, 2000, baseBuy: 999);

            long result = ServerMarketPricing.ComputeReferenceBuyPrice(template, stock);

            Assert.Equal(999L, result);
        }

        [Fact]
        public void ComputeReferenceBuyPrice_ResourceFloorOverridesTinyD2OAndStockPrices()
        {
            var template = MakeResourceTemplate(1, 1);
            var stock = MakeStock(5000, 5000, 10000, baseBuy: 1, baseSell: 2);

            Assert.Equal(116L, ServerMarketPricing.ComputeReferenceBuyPrice(template, stock));
            Assert.Equal(232L, ServerMarketPricing.ComputeReferenceSellPrice(template, stock));
        }

        [Fact]
        public void ComputeReferenceBuyPrice_HighLevelResourceScalesWithItemLevel()
        {
            var template = MakeResourceTemplate(200, 1);
            var stock = MakeStock(500, 500, 1000, baseBuy: 10, baseSell: 20);

            var reference = ServerMarketPricing.ComputeReferenceBuyPrice(template, stock);

            Assert.True(reference > 25000, $"Expected high-level resource reference, got {reference}");
        }

        [Fact]
        public void ComputeReferenceSellPrice_FallsBackToTwoTimesBuyPrice()
        {
            var template = MakeTemplate(level: 0, price: 100);
            long buyRef = ServerMarketPricing.ComputeReferenceBuyPrice(template, null);
            long sellRef = ServerMarketPricing.ComputeReferenceSellPrice(template, null);

            Assert.Equal(buyRef * 2, sellRef);
        }

        // ── TargetStock / MaxStock by level ──────────────────────────────────────

        [Theory]
        [InlineData(1,   5000, 10000)]
        [InlineData(19,  5000, 10000)]
        [InlineData(20,  3000, 6000)]
        [InlineData(49,  3000, 6000)]
        [InlineData(50,  2000, 4000)]
        [InlineData(99,  2000, 4000)]
        [InlineData(100, 1000, 2000)]
        [InlineData(149, 1000, 2000)]
        [InlineData(150, 500,  1000)]
        [InlineData(200, 500,  1000)]
        public void ComputeTargetAndMaxStock_ByLevel(uint level, long expectedTarget, long expectedMax)
        {
            var template = MakeTemplate(level);
            Assert.Equal(expectedTarget, ServerMarketPricing.ComputeTargetStock(template));
            Assert.Equal(expectedMax, ServerMarketPricing.ComputeMaxStock(template));
        }

        // ── SnapToValidLot ────────────────────────────────────────────────────────

        [Theory]
        [InlineData(1,   1)]
        [InlineData(5,   5)]
        [InlineData(9,   9)]
        [InlineData(10,  10)]
        [InlineData(15,  10)]
        [InlineData(99,  90)]
        [InlineData(100, 100)]
        [InlineData(150, 100)]
        [InlineData(250, 200)]
        [InlineData(0,   1)]
        public void SnapToValidLot_CorrectBehavior(int input, int expected)
        {
            Assert.Equal(expected, ServerMarketPricing.SnapToValidLot(input));
        }

        // ── ComputeDesiredVisible ─────────────────────────────────────────────────

        [Theory]
        [InlineData(0,   0)]
        [InlineData(1,   1)]
        [InlineData(19,  1)]
        [InlineData(20,  2)]
        [InlineData(199, 2)]
        [InlineData(200, 3)]
        [InlineData(1000, 3)]
        public void ComputeDesiredVisible_ByStockLevel(long stock, int expected)
        {
            var rec = MakeStock(stock, 1000, 2000);
            Assert.Equal(expected, ServerMarketPricing.ComputeDesiredVisible(rec));
        }

        [Fact]
        public void GetDesiredVisibleLots_ReturnsRealHdvLotSizes()
        {
            Assert.Equal(new int[0], ServerMarketPricing.GetDesiredVisibleLots(MakeStock(0, 1000, 2000)));
            Assert.Equal(new[] { 1 }, ServerMarketPricing.GetDesiredVisibleLots(MakeStock(1, 1000, 2000)));
            Assert.Equal(new[] { 1 }, ServerMarketPricing.GetDesiredVisibleLots(MakeStock(19, 1000, 2000)));
            Assert.Equal(new[] { 1, 10 }, ServerMarketPricing.GetDesiredVisibleLots(MakeStock(20, 1000, 2000)));
            Assert.Equal(new[] { 1, 10 }, ServerMarketPricing.GetDesiredVisibleLots(MakeStock(199, 1000, 2000)));
            Assert.Equal(new[] { 1, 10, 100 }, ServerMarketPricing.GetDesiredVisibleLots(MakeStock(200, 1000, 2000)));
        }

        [Fact]
        public void DungeonKey_Level40_IsFarBelowOldCraftMarkupPrice()
        {
            var template = MakeDungeonKeyTemplate(40, 1);
            var stock = MakeStock(3000, 3000, 6000, baseBuy: 1, baseSell: 2);

            var buyRef = ServerMarketPricing.ComputeReferenceBuyPrice(template, stock);
            var sell = ServerMarketPricing.ComputeSellPrice(stock, template);

            Assert.Equal(3080L, buyRef);
            Assert.Equal(7392L, sell);
            Assert.True(sell < 20000, $"Level 40 key must stay cheap, got {sell}");
            Assert.True(sell < 654972, "Must not keep the old 654972 kamas HDV price");
        }

        [Fact]
        public void DungeonKey_Level10_IsCheaperThanLevel40()
        {
            var low = MakeDungeonKeyTemplate(10, 100);
            var mid = MakeDungeonKeyTemplate(40, 100);
            var stockLow = MakeStock(5000, 5000, 10000);
            var stockMid = MakeStock(3000, 3000, 6000);

            var lowSell = ServerMarketPricing.ComputeSellPrice(stockLow, low);
            var midSell = ServerMarketPricing.ComputeSellPrice(stockMid, mid);

            Assert.Equal(1632L, lowSell);
            Assert.True(lowSell < midSell, $"Level 10 key ({lowSell}) must be cheaper than level 40 ({midSell})");
        }

        [Fact]
        public void DungeonKey_DoesNotUseLastResortMarkup()
        {
            var template = MakeDungeonKeyTemplate(40);
            Assert.Equal(ServerMarketPricing.CategorySellMarkup, ServerMarketPricing.GetSellMarkup(template));
            Assert.True(ServerMarketPricing.IsDungeonKeyTemplate(template));
        }

        [Fact]
        public void SmithmagicRune_Do_IsFarBelowOldResourceFloorPrice()
        {
            var template = MakeRuneTemplate(50, "Rune Do");
            var stock = MakeStock(2000, 2000, 4000, baseBuy: 12, baseSell: 24);

            var buyRef = ServerMarketPricing.ComputeReferenceBuyPrice(template, stock);
            var sell = ServerMarketPricing.ComputeSellPrice(stock, template);

            Assert.Equal(680L, buyRef);
            Assert.Equal(1632L, sell);
            Assert.True(sell < 38916, $"Rune Do must drop below the old 38916 price, got {sell}");
        }

        [Fact]
        public void SmithmagicRune_Fo_IsCheap_GaPa_StaysValuable()
        {
            var fo = MakeRuneTemplate(1, "Rune Fo");
            var gaPa = MakeRuneTemplate(100, "Rune Ga Pa");
            var foStock = MakeStock(5000, 5000, 10000, baseBuy: 10, baseSell: 20);
            var gaStock = MakeStock(1000, 1000, 2000, baseBuy: 15, baseSell: 30);

            var foSell = ServerMarketPricing.ComputeSellPrice(foStock, fo);
            var gaSell = ServerMarketPricing.ComputeSellPrice(gaStock, gaPa);

            Assert.Equal(62L, foSell);
            Assert.Equal(48000L, gaSell);
            Assert.True(gaSell > foSell * 100, $"Ga Pa ({gaSell}) must stay much more expensive than Fo ({foSell})");
        }

        [Fact]
        public void SmithmagicRune_DoesNotUseLastResortMarkup()
        {
            var template = MakeRuneTemplate(50, "Rune Do");
            Assert.Equal(ServerMarketPricing.CategorySellMarkup, ServerMarketPricing.GetSellMarkup(template));
            Assert.True(ServerMarketPricing.IsSmithmagicRuneTemplate(template));
        }

        [Fact]
        public void RegularResource_StillUsesLastResortMarkup()
        {
            var template = MakeResourceTemplate(40, 1);
            Assert.Equal(ServerMarketPricing.LastResortSellMarkup, ServerMarketPricing.GetSellMarkup(template));
        }
    }
}

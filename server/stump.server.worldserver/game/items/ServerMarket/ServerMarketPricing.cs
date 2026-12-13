using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.ServerMarket;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Dungeon;
using Stump.Server.WorldServer.Game.Jobs;

namespace Stump.Server.WorldServer.Game.Items.ServerMarket
{
    public static class ServerMarketPricing
    {
        private static readonly object DropProfileLock = new object();
        private static Dictionary<int, DropProfile> s_dropProfiles;

        public const double LastResortSellMarkup = 5.0;
        public const double CategorySellMarkup = 1.0;
        public const double ServerBuyHintLowerMultiplier = 0.75;
        public const double ServerBuyHintUpperMultiplier = 1.25;
        public const double MaxPlayerListingAcceptanceChance = 0.85;
        public const double MinPlayerListingAcceptanceChance = 0.005;

        /// <summary>
        /// Compute the reference buy price for an item.
        /// Authority: server_market_stock.BaseBuyPrice. Falls back to D2O template.Price for seeding.
        /// </summary>
        public static long ComputeReferenceBuyPrice(ItemTemplate template, ServerMarketStockRecord stock)
        {
            return ComputeReferenceBuyPrice(template, stock, new HashSet<int>());
        }

        private static long ComputeReferenceBuyPrice(ItemTemplate template, ServerMarketStockRecord stock, HashSet<int> visited)
        {
            if (IsDungeonKeyTemplate(template))
                return ComputeDungeonKeyReference(template);

            if (IsSmithmagicRuneTemplate(template))
                return ComputeSmithmagicRuneReference(template);

            var configuredPrice = stock != null && stock.BaseBuyPrice > 0
                ? stock.BaseBuyPrice
                : 0;

            return new[]
            {
                configuredPrice,
                SeedPrice(template),
                ComputeItemLevelReference(template),
                ComputeLootReference(template),
                ComputeCraftReference(template, visited)
            }.Max();
        }

        /// <summary>
        /// Compute the reference sell price for an item.
        /// Authority: server_market_stock.BaseSellPrice. Falls back to D2O template.Price * 2 for seeding.
        /// </summary>
        public static long ComputeReferenceSellPrice(ItemTemplate template, ServerMarketStockRecord stock)
        {
            var minimumLastResortReference = ComputeReferenceBuyPrice(template, stock) * 2;
            if (stock != null && stock.BaseSellPrice > 0)
                return Math.Max(stock.BaseSellPrice, minimumLastResortReference);

            return minimumLastResortReference;
        }

        public static bool IsDungeonKeyTemplate(ItemTemplate template)
        {
            if (template == null)
                return false;

            if (template.TypeId == (int)ItemTypeEnum.CLEF)
                return true;

            try
            {
                var manager = DungeonManager.Instance;
                return manager != null && manager.IsDungeonKeyItem(template.Id);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSmithmagicRuneTemplate(ItemTemplate template)
        {
            return template != null && template.TypeId == (int)ItemTypeEnum.RUNE_DE_FORGEMAGIE;
        }

        public static double GetSellMarkup(ItemTemplate template)
        {
            if (IsDungeonKeyTemplate(template) || IsSmithmagicRuneTemplate(template))
                return CategorySellMarkup;

            return LastResortSellMarkup;
        }

        /// <summary>
        /// HDV price for dungeon keys, by dungeon level. Ignores craft cost:
        /// a level 40 key was ~655k because its recipe stacks resource floors then *5.
        /// </summary>
        public static long ComputeDungeonKeyReference(ItemTemplate template)
        {
            var level = template == null ? 1 : Math.Max(1, (int)template.Level);
            var value = 200.0 + level * 40.0 + level * level * 0.8;
            return Math.Max(200, (long)Math.Round(value));
        }

        /// <summary>
        /// HDV price for smithmagic runes. Uses rune power, not the resource
        /// item-level floor that made a Rune Do cost ~39k.
        /// </summary>
        public static long ComputeSmithmagicRuneReference(ItemTemplate template)
        {
            var level = template == null ? 1 : Math.Max(1, (int)template.Level);
            var name = TryGetTemplateName(template);

            if (ContainsIgnoreCase(name, "Ga Pa") || ContainsIgnoreCase(name, "Ga Pme"))
                return 20000;

            if (ContainsIgnoreCase(name, "Rune Ra") || ContainsIgnoreCase(name, " Ra "))
                return Math.Max(150, 150 + level * 15);

            if (ContainsIgnoreCase(name, "Rune Pa") || ContainsIgnoreCase(name, " Pa "))
                return Math.Max(40, 40 + level * 10);

            if (IsSpecialSmithmagicRuneName(name))
                return Math.Max(80, 80 + level * 12);

            if (level >= 95)
                return 20000;
            if (level >= 80)
                return 1500 + (level - 80) * 80;
            if (level >= 40)
                return 80 + level * 12;
            if (level >= 20)
                return 40 + level * 10;

            return Math.Max(20, 20 + level * 6);
        }

        private static readonly string[] SpecialRuneTokens =
        {
            "Do", "Po", "Invo", "Cri", "So", "Fui", "Tac", "Ré", "Re"
        };

        private static bool IsSpecialSmithmagicRuneName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            var tokens = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < tokens.Length; i++)
            {
                for (var j = 0; j < SpecialRuneTokens.Length; j++)
                {
                    if (string.Equals(tokens[i], SpecialRuneTokens[j], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        private static string TryGetTemplateName(ItemTemplate template)
        {
            if (template == null)
                return string.Empty;

            try
            {
                return template.Name ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool ContainsIgnoreCase(string value, string fragment)
        {
            return !string.IsNullOrEmpty(value)
                && value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static long SeedPrice(ItemTemplate template)
        {
            if (template == null)
                return 10;

            double basePrice = template.Price > 0 ? template.Price : 10;
            double levelMultiplier = 1.0 + (template.Level / 200.0);
            levelMultiplier = Math.Min(levelMultiplier, 10.0);

            return (long)(basePrice * levelMultiplier);
        }

        private static long ComputeItemLevelReference(ItemTemplate template)
        {
            if (template?.Type == null || template.Type.SuperType != ItemSuperTypeEnum.SUPERTYPE_RESOURCES)
                return 0;

            var level = Math.Max(1, template.Level);
            var floor = 100.0 + level * 12.0 + Math.Pow(level, 1.65) * 4.0;

            return Math.Max(100, (long)Math.Round(floor));
        }

        private static long ComputeLootReference(ItemTemplate template)
        {
            if (template?.Type == null || template.Type.SuperType != ItemSuperTypeEnum.SUPERTYPE_RESOURCES)
                return 0;

            var profile = TryGetDropProfile(template.Id);
            if (profile == null || profile.BestAverageDropRate <= 0)
                return 0;

            var baseValue = ComputeItemLevelReference(template);
            if (baseValue <= 0)
                return 0;

            var dropRate = Math.Max(0.01, profile.BestAverageDropRate);
            var rarityMultiplier = Math.Sqrt(10.0 / dropRate);
            rarityMultiplier = Math.Max(0.75, Math.Min(15.0, rarityMultiplier));

            var itemLevel = Math.Max(1, template.Level);
            if (profile.AverageDropperLevel > itemLevel)
            {
                var levelPressure = Math.Min(0.75, (profile.AverageDropperLevel - itemLevel) / 300.0);
                rarityMultiplier *= 1.0 + levelPressure;
            }

            return Math.Max(1, (long)Math.Round(baseValue * rarityMultiplier));
        }

        private static long ComputeCraftReference(ItemTemplate template, HashSet<int> visited)
        {
            if (template == null || template.Id <= 0)
                return 0;

            if (!visited.Add(template.Id))
                return 0;

            try
            {
                var recipes = JobManager.Instance.Recipes;
                if (recipes == null || !recipes.TryGetValue(template.Id, out var recipe) || recipe == null)
                    return 0;

                if (recipe.IngredientIds == null || recipe.Quantities == null || recipe.IngredientIds.Length == 0)
                    return 0;

                long total = 0;
                for (var i = 0; i < recipe.IngredientIds.Length && i < recipe.Quantities.Length; i++)
                {
                    var ingredient = recipe.Ingredients != null && i < recipe.Ingredients.Length
                        ? recipe.Ingredients[i]
                        : null;
                    if (ingredient == null)
                        continue;

                    var ingredientStock = TryGetStock(ingredient.Id);
                    var unitValue = ComputeReferenceBuyPrice(ingredient, ingredientStock, visited);
                    if (unitValue <= 0)
                        unitValue = Math.Max(1, SeedPrice(ingredient));

                    total += unitValue * (long)recipe.Quantities[i];
                }

                if (total <= 0)
                    return 0;

                return Math.Max(1, (long)Math.Round(total * 1.20));
            }
            catch
            {
                return 0;
            }
            finally
            {
                visited.Remove(template.Id);
            }
        }

        private static ServerMarketStockRecord TryGetStock(int itemId)
        {
            try
            {
                return ServerMarketManager.Instance.GetStock(itemId);
            }
            catch
            {
                return null;
            }
        }

        private static DropProfile TryGetDropProfile(int itemId)
        {
            var profiles = GetDropProfiles();
            return profiles != null && profiles.TryGetValue(itemId, out var profile) ? profile : null;
        }

        private static Dictionary<int, DropProfile> GetDropProfiles()
        {
            if (s_dropProfiles != null)
                return s_dropProfiles;

            lock (DropProfileLock)
            {
                if (s_dropProfiles != null)
                    return s_dropProfiles;

                s_dropProfiles = BuildDropProfiles();
                return s_dropProfiles;
            }
        }

        private static Dictionary<int, DropProfile> BuildDropProfiles()
        {
            try
            {
                return MonsterManager.Instance.GetTemplates()
                    .SelectMany(template => (template.DroppableItems ?? new List<DroppableItem>())
                        .Select(drop => new
                        {
                            Drop = drop,
                            AverageDropperLevel = GetAverageDropperLevel(template)
                        }))
                    .Where(entry => entry.Drop != null && entry.Drop.ItemId > 0)
                    .GroupBy(entry => (int)entry.Drop.ItemId)
                    .ToDictionary(
                        group => group.Key,
                        group =>
                        {
                            var best = group
                                .Select(entry => new
                                {
                                    Rate = GetAverageDropRate(entry.Drop),
                                    entry.AverageDropperLevel
                                })
                                .Where(entry => entry.Rate > 0)
                                .OrderByDescending(entry => entry.Rate)
                                .FirstOrDefault();

                            return best == null
                                ? new DropProfile(0, 0)
                                : new DropProfile(best.Rate, best.AverageDropperLevel);
                        });
            }
            catch
            {
                return new Dictionary<int, DropProfile>();
            }
        }

        private static double GetAverageDropRate(DroppableItem drop)
        {
            var rates = new[]
            {
                drop.DropRateForGrade1,
                drop.DropRateForGrade2,
                drop.DropRateForGrade3,
                drop.DropRateForGrade4,
                drop.DropRateForGrade5
            }.Where(rate => rate > 0).ToArray();

            return rates.Length == 0 ? 0 : rates.Average();
        }

        private static double GetAverageDropperLevel(MonsterTemplate template)
        {
            try
            {
                var grades = template.Grades;
                return grades == null || grades.Count == 0 ? 0 : grades.Average(grade => (double)grade.Level);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Calculate the price the server pays to buy items from players.
        /// </summary>
        public static long ComputeBuyPrice(ServerMarketStockRecord stock, ItemTemplate template)
        {
            long referencePrice = ComputeReferenceBuyPrice(template, stock);
            double stockRatio = StockRatio(stock);

            double multiplier;
            if (stock.CurrentStock >= stock.MaxStock)
                multiplier = 0.0; // saturated → refuse
            else if (stockRatio >= 1.5)
                multiplier = 0.20;
            else if (stockRatio >= 1.0)
                multiplier = 0.40;
            else if (stockRatio >= 0.5)
                multiplier = 0.60;
            else if (stockRatio >= 0.25)
                multiplier = 0.75;
            else
                multiplier = 0.90; // low stock → incentivize

            if (multiplier <= 0)
                return 0;

            return Math.Max(1, (long)(referencePrice * multiplier));
        }

        /// <summary>
        /// Calculate the price the server charges players when selling items.
        /// </summary>
        public static long ComputeSellPrice(ServerMarketStockRecord stock, ItemTemplate template)
        {
            long referencePrice = ComputeReferenceSellPrice(template, stock);
            long buyPrice = ComputeBuyPrice(stock, template);
            double stockRatio = StockRatio(stock);

            double multiplier;
            if (stockRatio < 0.25)
                multiplier = 2.50;
            else if (stockRatio < 0.50)
                multiplier = 2.00;
            else if (stockRatio < 1.00)
                multiplier = 1.50;
            else if (stockRatio < 1.50)
                multiplier = 1.20;
            else
                multiplier = 1.00;

            long sellPrice = (long)(referencePrice * multiplier * GetSellMarkup(template));

            // Enforce minimum spread: sell >= buy * 1.25
            if (buyPrice > 0)
            {
                long minSpread = (long)(buyPrice * 1.25);
                sellPrice = Math.Max(sellPrice, minSpread);
            }

            return Math.Max(sellPrice, 1);
        }

        public static long ComputeEquipmentSellPrice(long serverBuyUnitPrice)
        {
            if (serverBuyUnitPrice <= 0)
                return 0;

            return Math.Max(1, (long)(serverBuyUnitPrice * LastResortSellMarkup));
        }

        public static long ComputeHintLowerPrice(long hiddenReferencePrice)
        {
            if (hiddenReferencePrice <= 0)
                return 0;

            var rawLower = Math.Max(1, hiddenReferencePrice * ServerBuyHintLowerMultiplier);
            return Math.Max(1, RoundDownToHintStep(rawLower));
        }

        public static double ComputePlayerListingAcceptanceChance(long listingTotalPrice, long hiddenReferenceTotalPrice)
        {
            if (listingTotalPrice <= 0 || hiddenReferenceTotalPrice <= 0)
                return 0;

            var ratio = (double)listingTotalPrice / hiddenReferenceTotalPrice;
            var distance = Math.Abs(Math.Log(ratio));
            const double tolerance = 0.55;

            var chance = MaxPlayerListingAcceptanceChance *
                Math.Exp(-(distance * distance) / (2 * tolerance * tolerance));

            return Math.Max(MinPlayerListingAcceptanceChance, Math.Min(MaxPlayerListingAcceptanceChance, chance));
        }

        private static long RoundDownToHintStep(double value)
        {
            long step;
            if (value < 100)
                step = 1;
            else if (value < 1000)
                step = 5;
            else if (value < 10000)
                step = 50;
            else if (value < 100000)
                step = 500;
            else if (value < 1000000)
                step = 5000;
            else
                step = 50000;

            return (long)(Math.Floor(value / step) * step);
        }

        /// <summary>
        /// Ratio of current stock to target stock. Used to adjust prices.
        /// </summary>
        public static double StockRatio(ServerMarketStockRecord stock)
        {
            if (stock == null || stock.TargetStock <= 0)
                return 0.5;

            long current = Math.Max(0, stock.CurrentStock);
            return (double)current / stock.TargetStock;
        }

        /// <summary>
        /// Compute the target stock level for an item based on its level.
        /// </summary>
        public static long ComputeTargetStock(ItemTemplate template)
        {
            if (template == null)
                return 1000;

            if (template.Level < 20)
                return 5000;
            if (template.Level < 50)
                return 3000;
            if (template.Level < 100)
                return 2000;
            if (template.Level < 150)
                return 1000;

            return 500;
        }

        /// <summary>
        /// Compute the max stock (saturation point) for an item based on its level.
        /// </summary>
        public static long ComputeMaxStock(ItemTemplate template)
        {
            return ComputeTargetStock(template) * 2;
        }

        /// <summary>
        /// Snap a quantity to a valid HDV lot size (1, 10, or 100).
        /// </summary>
        public static int SnapToValidLot(int quantity)
        {
            if (quantity >= 100)
                return (quantity / 100) * 100;
            if (quantity >= 10)
                return (quantity / 10) * 10;
            return Math.Max(1, quantity);
        }

        /// <summary>
        /// Compute the desired number of server listings visible in the HDV for an item.
        /// </summary>
        public static int ComputeDesiredVisible(ServerMarketStockRecord stock)
        {
            // One listing per lot size tier if stock is available
            long available = stock.CurrentStock;
            if (available >= 200)
                return 3; // 1, 10, 100
            if (available >= 20)
                return 2; // 1, 10
            if (available >= 1)
                return 1; // 1
            return 0;
        }

        public static int[] GetDesiredVisibleLots(ServerMarketStockRecord stock)
        {
            var desiredVisible = ComputeDesiredVisible(stock);
            if (desiredVisible <= 0)
                return new int[0];

            var lots = new[] { 1, 10, 100 };
            if (desiredVisible >= lots.Length)
                return lots;

            var result = new int[desiredVisible];
            Array.Copy(lots, result, desiredVisible);
            return result;
        }

        private sealed class DropProfile
        {
            public DropProfile(double bestAverageDropRate, double averageDropperLevel)
            {
                BestAverageDropRate = bestAverageDropRate;
                AverageDropperLevel = averageDropperLevel;
            }

            public double BestAverageDropRate { get; private set; }
            public double AverageDropperLevel { get; private set; }
        }
    }
}

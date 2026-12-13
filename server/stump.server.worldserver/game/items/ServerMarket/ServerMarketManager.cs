using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Timers;
using NLog;
using Stump.Core.Attributes;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Enums.Custom;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Database.Items.ServerMarket;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items.BidHouse;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Items.ServerMarket
{
    public class ServerMarketManager : DataManager<ServerMarketManager>, ISaveable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random ServerBuyerRandom = new Random();
        private static readonly object ServerBuyerRandomLock = new object();

        private Dictionary<int, ServerMarketStockRecord> m_stocks;
        private HashSet<int> m_marketItemTypes;
        private Dictionary<int, ServerMarketTemplateIndexEntry[]> m_templateIdsByType = new Dictionary<int, ServerMarketTemplateIndexEntry[]>();
        private readonly ConcurrentDictionary<int, object> m_stockLocks = new ConcurrentDictionary<int, object>();
        private System.Timers.Timer m_restockTimer;
        private bool m_isRestocking;

        [Variable(true)]
        public static bool Enabled = true;

        public const int SYSTEM_OWNER_ID = 0;
        private const int EquipmentServerListingCount = 6;
        private const int EquipmentServerListingQuantity = 1;
        private static readonly TimeSpan PlayerListingDecisionDelay = TimeSpan.FromHours(1);
        private static readonly HashSet<ItemSuperTypeEnum> ServerMarketExcludedSuperTypes = new HashSet<ItemSuperTypeEnum>
        {
            ItemSuperTypeEnum.SUPERTYPE_UNKNOWN_0,
            ItemSuperTypeEnum.SUPERTYPE_QUEST
        };
        private static readonly HashSet<int> ServerMarketExcludedTitleGrantItemIds = new HashSet<int>
        {
            10275,
            13023,
            13026,
            13032,
            (int)ItemIdEnum.POTION_DE_CHASSEUR_DE_TRESOR_15236
        };

        [Initialization(typeof(BidHouseManager))]
        public override void Initialize()
        {
            m_stocks = new Dictionary<int, ServerMarketStockRecord>();
            m_marketItemTypes = new HashSet<int>();
            m_templateIdsByType = new Dictionary<int, ServerMarketTemplateIndexEntry[]>();

            if (!Enabled)
            {
                Logger.Warn("ServerMarketManager disabled by configuration");
                return;
            }

            m_marketItemTypes = LoadMarketItemTypes();

            EnsurePendingUnsoldNotificationTable();

            var existingStocks = Database.Query<ServerMarketStockRecord>(ServerMarketStockRelator.FetchQuery);
            foreach (var stock in existingStocks)
                m_stocks[stock.ItemId] = stock;

            // Seed missing stock entries for every template the server market is allowed to sell.
            var marketTemplates = ItemManager.Instance.GetTemplates()
                .Where(IsAllowedServerMarketTemplate);

            int seededCount = 0;
            foreach (var template in marketTemplates)
            {
                if (!m_stocks.ContainsKey(template.Id))
                {
                    var stock = new ServerMarketStockRecord
                    {
                        ItemId = template.Id,
                        CurrentStock = ServerMarketPricing.ComputeTargetStock(template),
                        TargetStock = ServerMarketPricing.ComputeTargetStock(template),
                        MaxStock = ServerMarketPricing.ComputeMaxStock(template),
                        BaseBuyPrice = ServerMarketPricing.ComputeReferenceBuyPrice(template, null),
                        BaseSellPrice = ServerMarketPricing.ComputeReferenceSellPrice(template, null),
                        BuyEnabled = true,
                        SellEnabled = true,
                        DailyBuyLimit = 0,
                        DailySellLimit = 500
                    };
                    m_stocks[template.Id] = stock;
                    Database.Insert(stock);
                    stock.IsDirty = false;
                    seededCount++;
                }
            }

            if (seededCount > 0)
                Logger.Info("Seeded {0} new server market stock entries", seededCount);

            // Verify no duplicate listings from previous sessions
            ReconcileListings();

            // Create initial server listings where needed
            Restock();
            RebuildTemplateIndex();

            // Check player deposits frequently; the one-hour delay is enforced per listing.
            m_restockTimer = new System.Timers.Timer(60 * 1000);
            m_restockTimer.Elapsed += (s, e) =>
            {
                try { Restock(); }
                catch (Exception ex) { Logger.Error(ex, "Restock error"); }
            };
            m_restockTimer.AutoReset = true;
            m_restockTimer.Start();

            World.Instance.RegisterSaveableInstance(this);
            Logger.Info("ServerMarketManager initialized with {0} stock entries across {1} HDV item types",
                m_stocks.Count, m_marketItemTypes.Count);
        }

        public static bool IsServerMarketTemplate(ItemTemplate template)
        {
            return template?.Type != null
                && template.Id > 0
                && template.Id <= short.MaxValue
                && !ServerMarketExcludedSuperTypes.Contains(template.Type.SuperType)
                && !IsTitleGrantingTemplate(template);
        }

        public static bool IsTitleGrantingTemplate(ItemTemplate template)
        {
            if (template == null)
                return false;

            if (ServerMarketExcludedTitleGrantItemIds.Contains(template.Id))
                return true;

            var effects = template.Effects;
            return effects != null && effects.Any(effect => effect != null && effect.EffectId == EffectsEnum.Effect_AddTitle);
        }

        public bool IsAllowedServerMarketTemplate(ItemTemplate template)
        {
            return IsServerMarketTemplate(template)
                && (m_marketItemTypes == null || m_marketItemTypes.Contains((int)template.TypeId));
        }

        private HashSet<int> LoadMarketItemTypes()
        {
            var types = new HashSet<int>();

            foreach (var record in Database.Query<NpcActionRecord>(NpcActionRecordRelator.FetchQuery)
                         .Where(x => x.Type == NpcBidBuyAction.Discriminator || x.Type == NpcBidSellAction.Discriminator))
            {
                if (string.IsNullOrEmpty(record.Parameter0))
                    continue;

                foreach (var rawType in record.Parameter0.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int typeId;
                    if (int.TryParse(rawType, out typeId) && typeId > 0)
                        types.Add(typeId);
                }
            }

            if (types.Count == 0)
            {
                types = GetDefaultMarketItemTypes();
                Logger.Warn("No HDV item types found from BidBuy/BidSell NPC actions; using {0} safe item types from templates",
                    types.Count);
            }

            return types;
        }

        public IReadOnlyCollection<int> GetMarketItemTypes()
        {
            return m_marketItemTypes != null && m_marketItemTypes.Count > 0
                ? m_marketItemTypes
                : GetDefaultMarketItemTypes();
        }

        private static HashSet<int> GetDefaultMarketItemTypes()
        {
            return new HashSet<int>(ItemManager.Instance.GetTemplates()
                .Where(IsServerMarketTemplate)
                .Select(template => (int)template.TypeId)
                .Where(typeId => typeId > 0));
        }

        /// <summary>
        /// Remove any system listings that exceed available stock
        /// or are duplicates from incomplete shutdowns.
        /// </summary>
        private void ReconcileListings()
        {
            var systemItems = BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID);
            systemItems = systemItems.Where(x => !x.Sold).ToList();
            var validLots = new HashSet<uint>(BidHouseManager.Quantities.Select(x => (uint)x));

            foreach (var unsupported in systemItems.Where(x => x.Template == null || !IsAllowedServerMarketTemplate(x.Template)).ToList())
            {
                BidHouseManager.Instance.RemoveBidHouseItem(unsupported, removeOnly: true);
                systemItems.Remove(unsupported);
                Logger.Warn("Removed unsupported server market listing for item {0}",
                    unsupported.Template != null ? unsupported.Template.Id : unsupported.Record.ItemId);
            }

            foreach (var invalid in systemItems.Where(x =>
                ServerMarketQuoteService.IsEquipmentTemplate(x.Template)
                    ? x.Stack != EquipmentServerListingQuantity
                    : !validLots.Contains(x.Stack)).ToList())
            {
                BidHouseManager.Instance.RemoveBidHouseItem(invalid, removeOnly: true);
                systemItems.Remove(invalid);
                Logger.Warn("Removed invalid server market listing for item {0} with stack {1}",
                    invalid.Template.Id, invalid.Stack);
            }

            var duplicateListings = systemItems.Where(x => !ServerMarketQuoteService.IsEquipmentTemplate(x.Template))
                .GroupBy(x => new { x.Template.Id, x.Stack })
                .SelectMany(x => x.OrderBy(y => y.Price).ThenBy(y => y.Guid).Skip(1))
                .ToList();

            duplicateListings.AddRange(systemItems.Where(x => ServerMarketQuoteService.IsEquipmentTemplate(x.Template))
                .GroupBy(x => new { x.Template.Id, Effects = GetEffectsSignature(x.Effects) })
                .SelectMany(x => x.OrderBy(y => y.Price).ThenBy(y => y.Guid).Skip(1)));

            foreach (var duplicate in duplicateListings)
            {
                BidHouseManager.Instance.RemoveBidHouseItem(duplicate, removeOnly: true);
                systemItems.Remove(duplicate);
                Logger.Warn("Removed duplicate server market listing for item {0} with stack {1}",
                    duplicate.Template.Id, duplicate.Stack);
            }

            RepriceServerListings(systemItems);

            var byItem = systemItems.GroupBy(x => x.Template.Id);
            foreach (var group in byItem)
            {
                if (group.Any(x => ServerMarketQuoteService.IsEquipmentTemplate(x.Template)))
                    continue;

                if (m_stocks.TryGetValue(group.Key, out var stock))
                {
                    long totalListed = group.Sum(x => (long)x.Stack);
                    if (totalListed > stock.CurrentStock)
                    {
                        // Remove excess listings
                        foreach (var item in group)
                        {
                            BidHouseManager.Instance.RemoveBidHouseItem(item, removeOnly: true);
                            Logger.Warn("Removed excess listing for item {0} (listed {1} > stock {2})",
                                group.Key, totalListed, stock.CurrentStock);
                        }
                    }
                }
            }
        }

        private void RepriceServerListings(IEnumerable<BidHouseItem> listings)
        {
            foreach (var listing in listings)
            {
                if (listing == null || listing.Template == null || !listing.IsSystemListing || listing.Sold)
                    continue;

                var stock = GetStock(listing.Template.Id);
                if (stock == null)
                    continue;

                long unitPrice = ServerMarketQuoteService.IsEquipmentTemplate(listing.Template)
                    ? ComputeEquipmentServerSellUnitPrice(listing.Template, listing.Effects)
                    : ServerMarketPricing.ComputeSellPrice(stock, listing.Template);
                long totalPrice = unitPrice * listing.Stack;
                if (listing.Price == totalPrice)
                    continue;

                Logger.Info("Repriced server market listing {0} item {1} stack {2}: {3} -> {4}",
                    listing.Guid, listing.Template.Id, listing.Stack, listing.Price, totalPrice);
                listing.Price = totalPrice;
            }
        }

        #region Stock Access

        public ServerMarketStockRecord GetStock(int itemId)
        {
            m_stocks.TryGetValue(itemId, out var stock);
            return stock;
        }

        public object GetStockLock(int itemId)
        {
            return m_stockLocks.GetOrAdd(itemId, _ => new object());
        }

        public int GetActiveListedStock(int itemId)
        {
            return (int)BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID)
                .Where(x => x.Template.Id == itemId)
                .Sum(x => x.Stack);
        }

        public bool IsEligible(ItemTemplate template)
        {
            return template?.Type != null
                && template.Type.SuperTypeId == (int)ItemSuperTypeEnum.SUPERTYPE_RESOURCES;
        }

        #endregion

        #region Buy (Player buys from server listing)

        public bool TryBuyServerListing(Character buyer, BidHouseItem listing, int quantity, long requestedPrice)
        {
            if (listing == null || buyer == null)
                return false;

            if (!listing.IsSystemListing)
                return false;

            var template = listing.Template;
            if (template == null)
                return false;

            lock (GetStockLock(template.Id))
            {
                var stock = GetStock(template.Id);
                var isEquipment = ServerMarketQuoteService.IsEquipmentTemplate(template);
                var isStockBackedResource = stock != null && IsEligible(template);

                // 1. Verify listing is still valid
                if (listing.Sold)
                {
                    buyer.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 64);
                    return false;
                }

                // 2. Verify requested price matches listing price (frozen at creation)
                if (requestedPrice != listing.Price)
                    return false;

                if (isEquipment && quantity != EquipmentServerListingQuantity)
                    return false;

                // 3. Verify buyer has enough kamas
                if ((ulong)listing.Price > buyer.Kamas)
                {
                    buyer.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 63);
                    return false;
                }

                // 4. Detect if item will merge with an existing stack before AddItem
                var playerItem = ItemManager.Instance.CreatePlayerItem(buyer, template, quantity, listing.Effects);
                BasePlayerItem mergeTarget;
                bool willMerge = buyer.Inventory.IsStackable(playerItem, out mergeTarget)
                    && !mergeTarget.IsEquiped();

                // 5. Deduct kamas (kamas are destroyed — no seller to credit)
                long stockBefore = stock != null ? stock.CurrentStock : 0;
                buyer.Inventory.SubKamas((ulong)listing.Price);

                // 6. Add item to inventory (may merge and delete playerItem)
                var addedItem = buyer.Inventory.AddItem(playerItem);

                // 7. Mark origin MarketLocked — use correct GUID (existing stack if merged)
                int targetGuid = willMerge ? mergeTarget.Guid : addedItem.Guid;
                MarkItemOrigin(buyer.Id, targetGuid, template.Id,
                    ItemOriginType.Market, marketLocked: true);

                // Server listings are permanent last-resort offers: buying them creates an item,
                // but does not consume the displayed HDV lot.
                long stockAfter = stock != null ? stock.CurrentStock : stockBefore;

                // 8. Keep buy counters for analytics; they no longer enforce a limit.
                var limit = GetOrCreateDailyLimit(buyer.Account.Id, buyer.Id, template.Id);
                limit.BoughtQuantity += quantity;
                limit.KamasDestroyed += listing.Price;
                ExecuteDb(() => Database.Update(limit));

                // 9. Log transaction
                LogTransaction(buyer.Account.Id, buyer.Id, buyer.Name,
                    template.Id, targetGuid, listing.Guid,
                    TransactionType.BuyFromServer, quantity,
                    listing.Price / quantity, listing.Price,
                    stockBefore, stockAfter,
                    isEquipment ? "Finite server equipment roll listing"
                        : isStockBackedResource ? "Infinite server resource listing" : "Infinite server listing");

                if (isEquipment)
                {
                    BidHouseManager.Instance.RemoveBidHouseItem(listing, removeOnly: true);
                    CreateReplacementEquipmentListing(stock, template);
                }

                return true;
            }
        }

        #endregion

        #region Buy (Server buys player listing)

        public bool TryBuyPlayerListing(BidHouseItem listing)
        {
            if (listing == null || listing.Sold || listing.IsSystemListing)
                return false;

            var template = listing.Template;
            if (!ServerMarketQuoteService.TryGetServerBuyOffer(listing, out var unitOffer, out var quoteReason))
                return false;

            lock (GetStockLock(template.Id))
            {
                var quantity = (int)listing.Stack;
                if (quantity <= 0)
                    return false;

                var stock = GetStock(template.Id);
                if (stock != null && stock.CurrentStock + quantity > stock.MaxStock)
                    return false;

                var limit = GetOrCreateDailyLimit(listing.Record.OwnerId, null, template.Id);
                var dailySellLimit = stock != null ? stock.DailySellLimit : GetEquipmentDailySellLimit(template);
                if (limit.SoldQuantity + quantity > dailySellLimit)
                    return false;

                if (unitOffer <= 0)
                    return false;

                long hiddenReferenceTotal = unitOffer * quantity;
                var acceptanceChance = ServerMarketPricing.ComputePlayerListingAcceptanceChance(
                    listing.Price, hiddenReferenceTotal);
                if (!RollServerBuyerDecision(acceptanceChance))
                    return false;

                long stockBefore = stock != null ? stock.CurrentStock : 0;
                listing.CreditSellerForSale();

                if (stock != null)
                {
                    BidHouseManager.Instance.RemoveBidHouseItem(listing);
                    stock.CurrentStock += quantity;
                    stock.IsDirty = true;
                }
                else
                {
                    ConvertPlayerListingToServerListing(listing, unitOffer);
                }

                limit.SoldQuantity += quantity;
                limit.KamasCreated += listing.Price;
                ExecuteDb(() => Database.Update(limit));

                LogTransaction(listing.Record.OwnerId, null, null,
                    template.Id, null, listing.Guid,
                    TransactionType.SellToServer, quantity,
                    listing.Price / quantity, listing.Price,
                    stockBefore, stock != null ? stock.CurrentStock : stockBefore,
                    string.Format("Server buyer accepted player listing: {0}; hiddenUnit={1}; chance={2:0.000}",
                        quoteReason, unitOffer, acceptanceChance));

                Logger.Info("Server market bought player listing {0}: item {1} stack {2} price {3} hiddenUnit {4} chance {5:0.000}",
                    listing.Guid, template.Id, quantity, listing.Price, unitOffer, acceptanceChance);

                return true;
            }
        }

        private void ConvertPlayerListingToServerListing(BidHouseItem listing, long serverBuyUnitPrice)
        {
            if (listing == null)
                return;

            var isEquipment = ServerMarketQuoteService.IsEquipmentTemplate(listing.Template);
            var unitSellPrice = isEquipment
                ? ComputeEquipmentServerSellUnitPrice(listing.Template, listing.Effects)
                : ServerMarketPricing.ComputeEquipmentSellPrice(serverBuyUnitPrice);

            listing.Record.OwnerId = SYSTEM_OWNER_ID;
            listing.Record.Sold = false;
            listing.Record.SellDate = DateTime.MinValue;
            if (isEquipment)
                listing.Record.Stack = EquipmentServerListingQuantity;
            listing.Record.Price = unitSellPrice * listing.Record.Stack;
            listing.Record.IsDirty = true;

            if (isEquipment)
                TrimEquipmentListings(listing.Template, BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID)
                    .Where(x => x.Template != null && x.Template.Id == listing.Template.Id)
                    .ToList());

            Logger.Info("Server market converted player equipment listing {0} into server listing: item {1} stack {2} price {3}",
                listing.Guid, listing.Template.Id, listing.Stack, listing.Price);
        }

        private static bool RollServerBuyerDecision(double chance)
        {
            if (chance <= 0)
                return false;

            lock (ServerBuyerRandomLock)
            {
                return ServerBuyerRandom.NextDouble() <= chance;
            }
        }

        private void BuyEligiblePlayerListings()
        {
            var listings = BidHouseManager.Instance.GetActiveBidHouseItems()
                .Where(IsServerEvaluatedListing)
                .Where(IsReadyForServerDecision)
                .OrderBy(x => x.Price)
                .ToList();

            foreach (var listing in listings)
            {
                if (!TryBuyPlayerListing(listing))
                    ExpirePlayerListing(listing, "Server buyer refused player listing");
            }
        }

        public ServerMarketEvaluationResult ForceEvaluatePlayerListings(int? ownerAccountId = null, int? itemId = null)
        {
            var listings = BidHouseManager.Instance.GetActiveBidHouseItems()
                .Where(IsServerEvaluatedListing)
                .Where(x => !ownerAccountId.HasValue || x.Record.OwnerId == ownerAccountId.Value)
                .Where(x => !itemId.HasValue || x.Template.Id == itemId.Value)
                .OrderBy(x => x.Price)
                .ToList();

            var result = new ServerMarketEvaluationResult
            {
                EvaluatedListings = listings.Count
            };

            foreach (var listing in listings)
            {
                if (TryBuyPlayerListing(listing))
                {
                    result.BoughtListings++;
                    result.BoughtLots += listing.Stack;
                    result.KamasCreated += listing.Price;
                }
                else
                {
                    ExpirePlayerListing(listing, "Admin-forced server buyer refused player listing");
                    result.ExpiredListings++;
                    result.ExpiredLots += listing.Stack;
                }
            }

            return result;
        }

        private bool IsReadyForServerDecision(BidHouseItem listing)
        {
            if (listing == null || listing.IsSystemListing || listing.Sold)
                return false;

            return DateTime.Now - listing.Record.SellDate >= PlayerListingDecisionDelay;
        }

        private bool IsServerEvaluatedListing(BidHouseItem listing)
        {
            return listing?.Template?.Type != null
                && !listing.IsSystemListing
                && !listing.Sold
                && IsServerMarketTemplate(listing.Template);
        }

        private int GetEquipmentDailySellLimit(ItemTemplate template)
        {
            if (template == null)
                return 0;

            if (template.Level >= 150)
                return 5;
            if (template.Level >= 100)
                return 10;
            if (template.Level >= 50)
                return 20;

            return 50;
        }

        private void ExpirePlayerListing(BidHouseItem listing, string reason)
        {
            if (listing == null || listing.Sold || listing.IsSystemListing)
                return;

            ReturnListingToOwnerBank(listing);
            NotifyOrQueueUnsoldListing(listing);
            BidHouseManager.Instance.RemoveBidHouseItem(listing);

            LogTransaction(listing.Record.OwnerId, null, null,
                listing.Template.Id, null, listing.Guid,
                TransactionType.ListingExpired, (int)listing.Stack,
                listing.Stack > 0 ? listing.Price / listing.Stack : 0,
                listing.Price, 0, 0, reason);

            Logger.Info("Server market expired player listing {0}: item {1} stack {2} price {3}",
                listing.Guid, listing.Template.Id, listing.Stack, listing.Price);
        }

        private void ReturnListingToOwnerBank(BidHouseItem listing)
        {
            var character = World.Instance.GetCharacter(x => x.Account.Id == listing.Record.OwnerId);
            if (character != null)
            {
                var bankItem = new BankItem(character, CreateBankItemRecord(listing));
                character.Bank.AddItem(bankItem, false);
                character.Bank.Save(Database);
                // Re-synchronise le suivi de recettes (sac+banque+coffre+monture)
                // sans polluer la vue d'un dialogue de stockage ouvert.
                if (character.Dialog == null)
                    InventoryHandler.SendRecipeBankSnapshotMessage(character);
                return;
            }

            ExecuteDb(() => Database.Insert(CreateBankItemRecord(listing)));
        }

        private BankItemRecord CreateBankItemRecord(BidHouseItem listing)
        {
            return new BankItemRecord
            {
                Id = BankItemRecord.PopNextId(),
                OwnerAccountId = listing.Record.OwnerId,
                Template = listing.Template,
                Stack = listing.Stack,
                Effects = new List<EffectBase>(listing.Effects),
                IsNew = true
            };
        }

        private void NotifyOrQueueUnsoldListing(BidHouseItem listing)
        {
            if (listing?.Template == null || listing.Template.Id <= 0 || listing.Template.Id > short.MaxValue)
                return;

            var character = World.Instance.GetCharacter(x => x.Account.Id == listing.Record.OwnerId);
            if (character != null)
            {
                InventoryHandler.SendExchangeBidHouseUnsoldItemsMessage(character.Client,
                    new[] { new ObjectItemGenericQuantity((ushort)listing.Template.Id, listing.Stack) });
                return;
            }

            QueuePendingUnsoldNotification(listing.Record.OwnerId, listing.Template.Id, listing.Stack);
        }

        private void QueuePendingUnsoldNotification(int accountId, int itemId, uint quantity)
        {
            EnsurePendingUnsoldNotificationTable();
            ExecuteDb(() => Database.Execute(
                "INSERT INTO `server_market_unsold_notifications` (`AccountId`,`ItemId`,`Quantity`,`CreatedAt`) VALUES (@0,@1,@2,@3)",
                accountId,
                itemId,
                quantity > int.MaxValue ? int.MaxValue : (int)quantity,
                DateTime.Now));
        }

        public void SendPendingUnsoldNotifications(Character character)
        {
            if (character?.Client == null)
                return;

            EnsurePendingUnsoldNotificationTable();

            var rows = ExecuteDb(() => Database.Query<PendingUnsoldNotificationRow>(
                "SELECT `ItemId`, SUM(`Quantity`) AS `Quantity` FROM `server_market_unsold_notifications` WHERE `AccountId`=@0 GROUP BY `ItemId`",
                character.Account.Id).ToArray());

            if (rows.Length == 0)
                return;

            ExecuteDb(() => Database.Execute(
                "DELETE FROM `server_market_unsold_notifications` WHERE `AccountId`=@0",
                character.Account.Id));

            var items = rows
                .Where(row => row.ItemId > 0 && row.ItemId <= short.MaxValue && row.Quantity > 0)
                .Select(row => new ObjectItemGenericQuantity((ushort)row.ItemId,
                    row.Quantity > uint.MaxValue ? uint.MaxValue : (uint)row.Quantity))
                .ToArray();

            if (items.Length > 0)
                InventoryHandler.SendExchangeBidHouseUnsoldItemsMessage(character.Client, items);
        }

        private void EnsurePendingUnsoldNotificationTable()
        {
            ExecuteDb(() => Database.Execute(@"
CREATE TABLE IF NOT EXISTS `server_market_unsold_notifications` (
  `Id` INT NOT NULL AUTO_INCREMENT,
  `AccountId` INT NOT NULL,
  `ItemId` INT NOT NULL,
  `Quantity` INT NOT NULL,
  `CreatedAt` DATETIME NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `idx_server_market_unsold_notifications_account` (`AccountId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8;"));
        }

        private sealed class PendingUnsoldNotificationRow
        {
            public int ItemId { get; set; }
            public long Quantity { get; set; }
        }

        #endregion

        #region Daily Limits

        public ServerMarketDailyLimitRecord GetOrCreateDailyLimit(int accountId, int? characterId, int itemId)
        {
            var today = DateTime.Today;
            var existing = ExecuteDb(() => Database.Query<ServerMarketDailyLimitRecord>(
                string.Format(ServerMarketDailyLimitRelator.FetchByAccountItemDate,
                    accountId, itemId, today.ToString("yyyy-MM-dd"))).ToList().FirstOrDefault());

            if (existing != null)
                return existing;

            var limit = new ServerMarketDailyLimitRecord
            {
                AccountId = accountId,
                CharacterId = characterId,
                ItemId = itemId,
                DateKey = today,
                BoughtQuantity = 0,
                SoldQuantity = 0,
                KamasCreated = 0,
                KamasDestroyed = 0,
                IsDirty = true
            };
            ExecuteDb(() => Database.Insert(limit));
            return limit;
        }

        public int GetDailyBuyRemaining(int accountId, int itemId)
        {
            return int.MaxValue;
        }

        public int GetDailySellRemaining(int accountId, int itemId)
        {
            var stock = GetStock(itemId);
            if (stock == null)
                return 0;

            var limit = GetOrCreateDailyLimit(accountId, null, itemId);
            return Math.Max(0, stock.DailySellLimit - limit.SoldQuantity);
        }

        #endregion

        #region Item Origin

        public ServerMarketItemOriginRecord GetItemOrigin(int playerItemId)
        {
            return ExecuteDb(() => Database.Query<ServerMarketItemOriginRecord>(
                string.Format(ServerMarketItemOriginRelator.FetchByPlayerItem, playerItemId))
                .ToList().FirstOrDefault());
        }

        public void MarkItemOrigin(int characterId, int playerItemId, int itemId,
            ItemOriginType origin, bool marketLocked)
        {
            var existing = GetItemOrigin(playerItemId);
            if (existing != null)
            {
                existing.Origin = (byte)origin;
                existing.MarketLocked = existing.MarketLocked || marketLocked;
                existing.IsDirty = true;
                ExecuteDb(() => Database.Update(existing));
            }
            else
            {
                var record = new ServerMarketItemOriginRecord
                {
                    PlayerItemId = playerItemId,
                    ItemId = itemId,
                    Origin = (byte)origin,
                    MarketLocked = marketLocked,
                    IsDirty = true
                };
                ExecuteDb(() => Database.Insert(record));
            }
        }

        public bool IsMarketLocked(int playerItemId)
        {
            var origin = GetItemOrigin(playerItemId);
            return origin != null && origin.MarketLocked;
        }

        #endregion

        #region Transactions

        public void LogTransaction(int? accountId, int? characterId, string characterName,
            int itemId, int? playerItemId, int? bidHouseItemId,
            TransactionType type, int quantity, long unitPrice, long totalPrice,
            long stockBefore, long stockAfter, string reason = null)
        {
            var record = new ServerMarketTransactionRecord
            {
                AccountId = accountId,
                CharacterId = characterId,
                CharacterName = characterName ?? "SYSTEM",
                ItemId = itemId,
                PlayerItemId = playerItemId,
                BidHouseItemId = bidHouseItemId,
                TransactionType = (byte)type,
                Quantity = quantity,
                UnitPrice = unitPrice,
                TotalPrice = totalPrice,
                StockBefore = stockBefore,
                StockAfter = stockAfter,
                Reason = reason,
                IsDirty = true
            };
            ExecuteDb(() => Database.Insert(record));
        }

        #endregion

        #region Restock

        /// <summary>
        /// Create server listings for items that need more visibility in the HDV.
        /// Thread-safe via anti-reentrance and per-item locks.
        /// </summary>
        public void Restock()
        {
            if (m_isRestocking)
                return;

            m_isRestocking = true;
            try
            {
                BuyEligiblePlayerListings();

                var activeListings = BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID)
                    .Where(x => x.Template != null && IsAllowedServerMarketTemplate(x.Template))
                    .ToList();
                RepriceServerListings(activeListings);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Restock failed");
            }
            finally
            {
                m_isRestocking = false;
            }
        }

        public void EnsureServerListingsForType(int typeId, int maxItemLevel)
        {
            if (typeId <= 0)
                return;

            if (!GetMarketItemTypes().Contains(typeId))
                return;

            var index = m_templateIdsByType;
            ServerMarketTemplateIndexEntry[] entries;
            if (index == null || !index.TryGetValue(typeId, out entries))
                return;

            foreach (var entry in entries)
            {
                if (entry.Template.Level > maxItemLevel)
                    continue;

                EnsureServerListings(entry.Stock, entry.Template);
            }
        }

        public IEnumerable<int> GetServerMarketTemplateIdsForType(int typeId, int maxItemLevel)
        {
            if (typeId <= 0 || !GetMarketItemTypes().Contains(typeId))
                return Enumerable.Empty<int>();

            var index = m_templateIdsByType;
            ServerMarketTemplateIndexEntry[] entries;
            if (index == null || !index.TryGetValue(typeId, out entries))
                return Enumerable.Empty<int>();

            return entries
                .Where(entry => entry.Template.Level <= maxItemLevel)
                .Select(entry => entry.Template.Id)
                .ToArray();
        }

        public void EnsureServerListingsForItem(int itemId, int maxItemLevel)
        {
            if (itemId <= 0)
                return;

            if (!m_stocks.TryGetValue(itemId, out var stock))
                return;

            if (!stock.BuyEnabled && !stock.SellEnabled)
                return;

            var template = ItemManager.Instance.TryGetTemplate(itemId);
            if (!IsAllowedServerMarketTemplate(template) || template.Level > maxItemLevel)
                return;

            EnsureServerListings(stock, template);
        }

        private void EnsureServerListings(ServerMarketStockRecord stock, ItemTemplate template)
        {
            if (stock == null || template == null)
                return;

            lock (GetStockLock(template.Id))
            {
                var activeListings = BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID)
                    .Where(x => x.Template != null && x.Template.Id == stock.ItemId)
                    .ToList();

                if (ServerMarketQuoteService.IsEquipmentTemplate(template))
                {
                    EnsureEquipmentServerListings(stock, template, activeListings);
                    return;
                }

                RepriceServerListings(activeListings);

                var desiredLots = BidHouseManager.Quantities.ToArray();
                var activeLotSizes = new HashSet<uint>(activeListings.Select(x => x.Stack));
                var missingLots = desiredLots.Where(x => !activeLotSizes.Contains((uint)x)).ToArray();
                if (missingLots.Length == 0)
                    return;

                foreach (var lotSize in missingLots)
                {
                    long unitPrice = ServerMarketPricing.ComputeSellPrice(stock, template);
                    BidHouseManager.Instance.CreateServerListing(template, lotSize, unitPrice);

                    LogTransaction(null, null, null, stock.ItemId, null, null,
                        TransactionType.ListingCreated, lotSize, unitPrice, unitPrice * lotSize,
                        stock.CurrentStock, stock.CurrentStock,
                        "Lazy restock: type=" + template.TypeId + " missingLot=" + lotSize);
                }
            }
        }

        private void RebuildTemplateIndex()
        {
            m_templateIdsByType = m_stocks.Values
                .Where(stock => stock.BuyEnabled || stock.SellEnabled)
                .Select(stock => new ServerMarketTemplateIndexEntry
                {
                    Stock = stock,
                    Template = ItemManager.Instance.TryGetTemplate(stock.ItemId)
                })
                .Where(entry => IsAllowedServerMarketTemplate(entry.Template))
                .GroupBy(entry => (int)entry.Template.TypeId)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .GroupBy(entry => entry.Template.Id)
                        .Select(grouped => grouped.First())
                        .OrderBy(entry => entry.Template.Id)
                        .ToArray());
        }

        private sealed class ServerMarketTemplateIndexEntry
        {
            public ServerMarketStockRecord Stock;
            public ItemTemplate Template;
        }

        private void EnsureEquipmentServerListings(ServerMarketStockRecord stock, ItemTemplate template, List<BidHouseItem> activeListings)
        {
            foreach (var invalid in activeListings.Where(x => x.Stack != EquipmentServerListingQuantity).ToList())
            {
                BidHouseManager.Instance.RemoveBidHouseItem(invalid, removeOnly: true);
                activeListings.Remove(invalid);
                Logger.Warn("Removed stack-based equipment server listing {0} for item {1} stack {2}",
                    invalid.Guid, template.Id, invalid.Stack);
            }

            RemoveDuplicateEquipmentListings(activeListings);
            TrimEquipmentListings(template, activeListings);
            RepriceServerListings(activeListings);

            var signatures = new HashSet<string>(activeListings.Select(x => GetEffectsSignature(x.Effects)));
            for (var slot = activeListings.Count; slot < EquipmentServerListingCount; slot++)
            {
                var created = CreateServerEquipmentListing(stock, template, signatures, slot);
                if (created == null)
                    break;

                activeListings.Add(created);
                signatures.Add(GetEffectsSignature(created.Effects));
            }
        }

        private void CreateReplacementEquipmentListing(ServerMarketStockRecord stock, ItemTemplate template)
        {
            var activeListings = BidHouseManager.Instance.GetBidHouseItemsByOwner(SYSTEM_OWNER_ID)
                .Where(x => x.Template != null && x.Template.Id == template.Id)
                .ToList();

            RemoveDuplicateEquipmentListings(activeListings);
            TrimEquipmentListings(template, activeListings);

            if (activeListings.Count >= EquipmentServerListingCount)
                return;

            var signatures = new HashSet<string>(activeListings.Select(x => GetEffectsSignature(x.Effects)));
            CreateServerEquipmentListing(stock, template, signatures, RollReplacementEquipmentTier());
        }

        private BidHouseItem CreateServerEquipmentListing(ServerMarketStockRecord stock, ItemTemplate template,
            ISet<string> existingSignatures, int tier)
        {
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var effects = GenerateEquipmentEffectsForTier(template, tier, attempt);
                var signature = GetEffectsSignature(effects);
                if (existingSignatures.Contains(signature))
                    continue;

                var unitPrice = ComputeEquipmentServerSellUnitPrice(template, effects);
                if (unitPrice <= 0)
                    continue;

                var listing = BidHouseManager.Instance.CreateServerListing(template,
                    EquipmentServerListingQuantity, unitPrice, effects);

                LogTransaction(null, null, null, template.Id, null, listing.Guid,
                    TransactionType.ListingCreated, EquipmentServerListingQuantity,
                    unitPrice, unitPrice,
                    stock != null ? stock.CurrentStock : 0,
                    stock != null ? stock.CurrentStock : 0,
                    "Equipment roll restock: tier=" + tier);

                return listing;
            }

            return null;
        }

        private List<EffectBase> GenerateEquipmentEffectsForTier(ItemTemplate template, int tier, int attempt)
        {
            switch (tier)
            {
                case 0:
                    return GenerateItemEffects(template, attempt == 0 ? EffectGenerationType.MinEffects : EffectGenerationType.Normal);
                case 1:
                    return PickEquipmentCandidate(template, takeHighest: false, candidateCount: 8);
                case 2:
                case 3:
                    return GenerateItemEffects(template, EffectGenerationType.Normal);
                case 4:
                    return PickEquipmentCandidate(template, takeHighest: true, candidateCount: 8);
                case 5:
                    return GenerateItemEffects(template, attempt == 0 ? EffectGenerationType.MaxEffects : EffectGenerationType.Normal);
                default:
                    return GenerateItemEffects(template, EffectGenerationType.Normal);
            }
        }

        private List<EffectBase> PickEquipmentCandidate(ItemTemplate template, bool takeHighest, int candidateCount)
        {
            var candidates = Enumerable.Range(0, Math.Max(1, candidateCount))
                .Select(_ => GenerateItemEffects(template, EffectGenerationType.Normal))
                .Select(effects => new
                {
                    Effects = effects,
                    Price = ServerMarketQuoteService.ComputeEquipmentBuyPrice(template, effects)
                })
                .OrderBy(x => x.Price)
                .ToArray();

            return takeHighest ? candidates.Last().Effects : candidates.First().Effects;
        }

        private static List<EffectBase> GenerateItemEffects(ItemTemplate template, EffectGenerationType generationType)
        {
            return template.Effects
                .Select(effect => EffectManager.Instance.IsUnRandomableWeaponEffect(effect.EffectId)
                    ? (EffectBase)effect.Clone()
                    : effect.GenerateEffect(EffectGenerationContext.Item, generationType))
                .ToList();
        }

        private static long ComputeEquipmentServerSellUnitPrice(ItemTemplate template, IEnumerable<EffectBase> effects)
        {
            var serverBuyUnitPrice = ServerMarketQuoteService.ComputeEquipmentBuyPrice(template, effects);
            return ServerMarketPricing.ComputeEquipmentSellPrice(serverBuyUnitPrice);
        }

        private static int RollReplacementEquipmentTier()
        {
            lock (ServerBuyerRandomLock)
            {
                return ServerBuyerRandom.Next(0, EquipmentServerListingCount);
            }
        }

        private static string GetEffectsSignature(IEnumerable<EffectBase> effects)
        {
            if (effects == null)
                return string.Empty;

            return string.Join("|", effects.Select(effect =>
                effect.Id + ":" + string.Join(",", effect.GetValues().Select(x => x != null ? x.ToString() : string.Empty))));
        }

        private void RemoveDuplicateEquipmentListings(List<BidHouseItem> activeListings)
        {
            var duplicates = activeListings
                .GroupBy(x => GetEffectsSignature(x.Effects))
                .SelectMany(x => x.OrderBy(y => y.Price).ThenBy(y => y.Guid).Skip(1))
                .ToList();

            foreach (var duplicate in duplicates)
            {
                BidHouseManager.Instance.RemoveBidHouseItem(duplicate, removeOnly: true);
                activeListings.Remove(duplicate);
                Logger.Warn("Removed duplicate equipment server listing {0} for item {1}",
                    duplicate.Guid, duplicate.Template.Id);
            }
        }

        private void TrimEquipmentListings(ItemTemplate template, List<BidHouseItem> activeListings)
        {
            var excessCount = activeListings.Count - EquipmentServerListingCount;
            if (excessCount <= 0)
                return;

            var excess = activeListings
                .OrderByDescending(x => x.Price)
                .ThenByDescending(x => x.Guid)
                .Take(excessCount)
                .ToList();

            foreach (var listing in excess)
            {
                BidHouseManager.Instance.RemoveBidHouseItem(listing, removeOnly: true);
                activeListings.Remove(listing);
                Logger.Warn("Removed excess equipment server listing {0} for item {1}",
                    listing.Guid, template.Id);
            }
        }

        #endregion

        #region Persistence

        public void Save()
        {
            foreach (var stock in m_stocks.Values.Where(s => s.IsDirty))
            {
                if (stock.Id == 0)
                {
                    ExecuteDb(() => Database.Insert(stock));
                    stock.IsDirty = false;
                }
                else
                {
                    ExecuteDb(() => Database.Update(stock));
                    stock.IsDirty = false;
                }
            }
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
            var ioPool = WorldServer.Instance != null ? WorldServer.Instance.IOTaskPool : null;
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

        #endregion
    }

    public class ServerMarketEvaluationResult
    {
        public int EvaluatedListings
        {
            get;
            set;
        }

        public int BoughtListings
        {
            get;
            set;
        }

        public uint BoughtLots
        {
            get;
            set;
        }

        public long KamasCreated
        {
            get;
            set;
        }

        public int ExpiredListings
        {
            get;
            set;
        }

        public uint ExpiredLots
        {
            get;
            set;
        }
    }

}

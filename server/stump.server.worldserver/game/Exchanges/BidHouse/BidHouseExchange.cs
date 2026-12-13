using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Items.BidHouse;
using Stump.Server.WorldServer.Game.Items.ServerMarket;
using Stump.Server.WorldServer.Handlers.Inventory;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Exchanges.BidHouse
{
    public class BidHouseExchange : IExchange
    {
        private readonly BidHouseExchanger m_exchanger;

        public BidHouseExchange(Character character, Npc npc, IEnumerable<int> types, int maxItemLevel, bool buy)
        {
            Character = character;
            Npc = npc;
            Types = NormalizeTypes(types);
            MaxItemLevel = maxItemLevel;
            Buy = buy;

            m_exchanger = new BidHouseExchanger(character, this);
        }

        public BidHouseExchange(Character character, IEnumerable<int> types, int maxItemLevel, bool buy)
        {
            Character = character;
            Types = NormalizeTypes(types);
            MaxItemLevel = maxItemLevel;
            Buy = buy;

            m_exchanger = new BidHouseExchanger(character, this);
        }

        public Character Character
        {
            get;
        }

        public Npc Npc
        {
            get;
            protected set;
        }

        public IEnumerable<int> Types
        {
            get;
            protected set;
        }

        public bool SupportsType(int typeId)
        {
            return Types.Contains(typeId);
        }

        public int MaxItemLevel
        {
            get;
            protected set;
        }

        public bool Buy
        {
            get;
            protected set;
        }

        public int CurrentViewedItem
        {
            get;
            protected set;
        }

        public void TrackCurrentViewedItem(int itemId)
        {
            CurrentViewedItem = itemId;
        }

        public ExchangeTypeEnum ExchangeType => Buy ? ExchangeTypeEnum.BIDHOUSE_BUY : ExchangeTypeEnum.BIDHOUSE_SELL;

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_EXCHANGE;

        private static IEnumerable<int> NormalizeTypes(IEnumerable<int> types)
        {
            var resolvedTypes = types != null
                ? types.Where(type => type > 0).Distinct().ToArray()
                : new int[0];

            return resolvedTypes.Length > 0
                ? resolvedTypes
                : ServerMarketManager.Instance.GetMarketItemTypes().ToArray();
        }

        #region IDialog Members

        public void Open()
        {
            if (Character.Dialoger != null)
                Character.Dialoger.Dialog.Close();

            Character.SetDialoger(m_exchanger);

            if (Buy)
            {
                InventoryHandler.SendExchangeStartedBidBuyerMessage(Character.Client, this);
            } 
            else
            {
                var items = BidHouseManager.Instance.GetBidHouseItems(Character.Account.Id, Types);
                InventoryHandler.SendExchangeStartedBidSellerMessage(Character.Client, this, items.Select(x => x.GetObjectItemToSellInBid()));
            }

            BidHouseManager.Instance.ItemAdded += OnBidHouseItemAdded;
            BidHouseManager.Instance.ItemRemoved += OnBidHouseItemRemoved;
            BidHouseManager.Instance.ItemUpdated += OnBidHouseItemUpdated;
        }

        public void Close()
        {
            InventoryHandler.SendExchangeLeaveMessage(Character.Client, DialogType, false);
            Character.CloseDialog(this);

            BidHouseManager.Instance.ItemAdded -= OnBidHouseItemAdded;
            BidHouseManager.Instance.ItemRemoved -= OnBidHouseItemRemoved;
            BidHouseManager.Instance.ItemUpdated -= OnBidHouseItemUpdated;
        }

        #region Functions

        public void UpdateCurrentViewedItem(int itemId)
        {
            CurrentViewedItem = itemId;

            if (Buy)
                ServerMarketManager.Instance.EnsureServerListingsForItem(itemId, MaxItemLevel);

            var categories = BidHouseManager.Instance.GetBidHouseCategories(itemId, MaxItemLevel, Buy).Select(x => x.GetBidExchangerObjectInfo(Buy));
            var averagePrice = !Buy && ServerMarketQuoteService.TryGetIndicativeServerBuyPrice(itemId, out var serverBuyPrice)
                ? serverBuyPrice
                : BidHouseManager.Instance.GetAveragePriceForItem(itemId, Buy);
            var lotPrices = Buy
                ? BidHouseManager.Instance.GetMinimalPricesForItem(itemId, systemOnly: true)
                : ServerMarketQuoteService.GetIndicativeServerBuyLotPrices(itemId);

            var template = Stump.Server.WorldServer.Game.Items.ItemManager.Instance.TryGetTemplate(itemId);
            var objectType = template != null ? (int)template.TypeId : 0;
            InventoryHandler.SendExchangeTypesItemsExchangerDescriptionForUserMessage(Character.Client, itemId, objectType, categories);
            InventoryHandler.SendExchangeBidPriceForSellerMessage(Character.Client, itemId, averagePrice, true, lotPrices);
        }

        #endregion

        #region Events

        private void OnBidHouseItemAdded(BidHouseItem item, BidHouseCategory category, bool newCategory)
        {
            if (Buy && !item.IsSystemListing)
                return;

            if (!SupportsType((int)item.Template.TypeId))
                return;

            if (newCategory)
                InventoryHandler.SendExchangeBidHouseGenericItemAddedMessage(Character.Client, item);

            if (CurrentViewedItem != item.Template.Id)
                return;

            if (newCategory)
                InventoryHandler.SendExchangeBidHouseInListAddedMessage(Character.Client, category, Buy);
            else
                InventoryHandler.SendExchangeBidHouseInListUpdatedMessage(Character.Client, category, Buy);
        }

        private void OnBidHouseItemRemoved(BidHouseItem item, BidHouseCategory category, bool categoryDeleted)
        {
            if (Buy && !item.IsSystemListing)
                return;

            if (!SupportsType((int)item.Template.TypeId))
                return;

            var isCurrentItem = CurrentViewedItem == item.Template.Id;
            var hasVisibleCategories = BidHouseManager.Instance.GetBidHouseCategories(item.Template.Id, MaxItemLevel, Buy).Any();

            if (!hasVisibleCategories)
            {
                if (isCurrentItem)
                    InventoryHandler.SendExchangeBidHouseInListRemovedMessage(Character.Client, category);

                CurrentViewedItem = 0;
                InventoryHandler.SendExchangeBidHouseGenericItemRemovedMessage(Character.Client, item);
                UpdateCurrentViewedItem(item.Template.Id);

                return;
            }  

            if (CurrentViewedItem != item.Template.Id)
                return;

            if (categoryDeleted)
                InventoryHandler.SendExchangeBidHouseInListRemovedMessage(Character.Client, category);
            else
                InventoryHandler.SendExchangeBidHouseInListUpdatedMessage(Character.Client, category, Buy);
        }

        private void OnBidHouseItemUpdated(BidHouseItem item, BidHouseCategory category)
        {
            if (Buy && !item.IsSystemListing)
                return;

            if (!SupportsType((int)item.Template.TypeId) || CurrentViewedItem != item.Template.Id)
                return;

            if (BidHouseManager.Instance.GetBidHouseCategories(item.Template.Id, MaxItemLevel, Buy).Any())
                InventoryHandler.SendExchangeBidHouseInListUpdatedMessage(Character.Client, category, Buy);
        }

        #endregion

        #endregion

        #region Network

        public SellerBuyerDescriptor GetBuyerDescriptor()
        {
            var types_ = new List<uint>();
            foreach (var type in Types)
            {
                types_.Add((uint)type);
            }
            var quants_ = new List<uint>();
            foreach (var quant in BidHouseManager.Quantities)
            {
                quants_.Add((uint)quant);
            }
            return new SellerBuyerDescriptor(quants_.ToArray(), types_.ToArray(), BidHouseManager.TaxPercent, BidHouseManager.TaxModificationPercent, (byte)MaxItemLevel, Character.Level, -1, (ushort)BidHouseManager.UnsoldDelay);
        }

        #endregion
    }
}

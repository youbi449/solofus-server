using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.Collections;
using Stump.Core.Extensions;
using Stump.Core.Pool;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database;
using Stump.Server.WorldServer.Database.Items.BidHouse;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items.Player;

namespace Stump.Server.WorldServer.Game.Items.BidHouse
{
    public class BidHouseManager : DataManager<BidHouseManager>, ISaveable
    {
        #region Fields

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private UniqueIdProvider m_idProvider;

        private ConcurrentList<BidHouseItem> m_bidHouseItems = new ConcurrentList<BidHouseItem>();
        private ConcurrentList<BidHouseCategory> m_bidHouseCategories = new ConcurrentList<BidHouseCategory>();
        private readonly object m_categoryIndexLock = new object();
        private readonly Dictionary<int, List<BidHouseCategory>> m_bidHouseCategoriesByTemplate = new Dictionary<int, List<BidHouseCategory>>();

        public const int SYSTEM_OWNER_ID = 0;

        public static int UnsoldDelay = 672;

        // Game rules: hardcoded on purpose, not configurable.
        public static float TaxPercent = 2;

        public static float TaxModificationPercent = 1;

        public static IEnumerable<int> Quantities = new[] { 1, 10, 100 };

        #endregion

        #region Creators

        public BidHouseItem CreateBidHouseItem(Character character, BasePlayerItem item, int amount, long price)
        {
            if (amount < 0)
                throw new ArgumentException("amount < 0", "amount");


            var guid = BidHouseItemRecord.PopNextId();
            var record = new BidHouseItemRecord // create the associated record
            {
                Id = guid,
                OwnerId = character.Account.Id,
                Price = price,
                SellDate = DateTime.Now,
                Template = item.Template,
                Stack = (uint)amount,
                Effects = new List<EffectBase>(item.Effects),
                IsNew = true
            };

            return new BidHouseItem(record);
        }

        /// <summary>
        /// Create a server-owned BidHouse listing with no tax, no expiration.
        /// </summary>
        public BidHouseItem CreateServerListing(ItemTemplate template, int quantity, long unitPrice, bool notify = false)
        {
            return CreateServerListing(template, quantity, unitPrice, ItemManager.Instance.GenerateItemEffects(template), notify);
        }

        /// <summary>
        /// Create a server-owned BidHouse listing with explicit effects, no tax, no expiration.
        /// </summary>
        public BidHouseItem CreateServerListing(ItemTemplate template, int quantity, long unitPrice, List<EffectBase> effects, bool notify = false)
        {
            if (quantity <= 0)
                throw new ArgumentException("quantity <= 0", "quantity");
            if (effects == null)
                throw new ArgumentNullException("effects");

            var guid = BidHouseItemRecord.PopNextId();
            var record = new BidHouseItemRecord
            {
                Id = guid,
                OwnerId = SYSTEM_OWNER_ID,
                Price = unitPrice * quantity,
                SellDate = DateTime.MinValue, // never expires
                Template = template,
                Stack = (uint)quantity,
                Effects = new List<EffectBase>(effects),
                IsNew = true
            };

            var item = new BidHouseItem(record);
            AddBidHouseItem(item, notify);
            return item;
        }

        #endregion

        #region Loading

        [Initialization(typeof(ItemManager))]
        public override void Initialize()
        {
            m_idProvider = new UniqueIdProvider(1);
            m_bidHouseItems = new ConcurrentList<BidHouseItem>(Database.Query<BidHouseItemRecord>(BidHouseItemRelator.FetchQuery).Select(x => new BidHouseItem(x)));

            foreach (var item in m_bidHouseItems)
            {
                if (item.Sold)
                    continue;

                var category = GetBidHouseCategory(item);

                if (category == null)
                {
                    category = new BidHouseCategory(m_idProvider.Pop(), item);
                    m_bidHouseCategories.Add(category);
                    AddCategoryIndex(category);
                }

                category.Items.Add(item);
            }

            World.Instance.RegisterSaveableInstance(this);
        }

        #endregion

        #region Getters

        public BidHouseCategory GetBidHouseCategory(BidHouseItem item)
        {
            if (item?.Template == null)
                return null;

            List<BidHouseCategory> categories;
            lock (m_categoryIndexLock)
            {
                if (!m_bidHouseCategoriesByTemplate.TryGetValue(item.Template.Id, out categories))
                    return null;

                categories = categories.ToList();
            }

            return categories.FirstOrDefault(x => x.IsValidForThisCategory(item));
        }

        public BidHouseCategory GetBidHouseCategory(uint categoryId) => m_bidHouseCategories.FirstOrDefault(x => x.Id == categoryId);

        public List<BidHouseCategory> GetBidHouseCategories(int itemId, int maxLevel, bool systemOnly = false)
        {
            List<BidHouseCategory> categories;
            lock (m_categoryIndexLock)
            {
                if (!m_bidHouseCategoriesByTemplate.TryGetValue(itemId, out categories))
                    return new List<BidHouseCategory>();

                categories = categories.ToList();
            }

            return categories.Where(x => x.ItemLevel <= maxLevel && !x.IsEmpty(systemOnly)).ToList();
        }

        public List<BidHouseItem> GetBidHouseItems(ItemTypeEnum type, int maxItemLevel, bool systemOnly = false) => m_bidHouseItems.Where(x => x.Template != null && x.Template.TypeId == (int)type && x.Template.Level <= maxItemLevel && !x.Sold && (!systemOnly || x.IsSystemListing))
                .GroupBy(x => x.Template.Id).Select(x => x.First()).ToList();

        public List<ulong> GetMinimalPricesForItem(int itemId, bool systemOnly = false)
        {
            List<ulong> Prices = new List<ulong>();

            var one = m_bidHouseItems.OrderBy(y => y.Price).FirstOrDefault(x => x.Template.Id == itemId && x.Stack == 1 && !x.Sold && (!systemOnly || x.IsSystemListing));
            if (one != null)
                Prices.Add((ulong)one.Price);
            else
                Prices.Add(0);

            var ten = m_bidHouseItems.OrderBy(y => y.Price).FirstOrDefault(x => x.Template.Id == itemId && x.Stack == 10 && !x.Sold && (!systemOnly || x.IsSystemListing));
            if (ten != null)
                Prices.Add((ulong)ten.Price);
            else
                Prices.Add(0);

            var hundred = m_bidHouseItems.OrderBy(y => y.Price).FirstOrDefault(x => x.Template.Id == itemId && x.Stack == 100 && !x.Sold && (!systemOnly || x.IsSystemListing));
            if (hundred != null)
                Prices.Add((ulong)hundred.Price);
            else
                Prices.Add(0);

            return Prices;
        }

        public List<BidHouseItem> GetSoldBidHouseItems(int ownerId) => m_bidHouseItems.Where(x => x.Record.OwnerId == ownerId && x.Sold).ToList();

        public List<BidHouseItem> GetActiveBidHouseItems() => m_bidHouseItems.Where(x => !x.Sold).ToList();

        public List<BidHouseItem> GetBidHouseItems(int ownerId, IEnumerable<int> types) => m_bidHouseItems.Where(x => x.Record.OwnerId == ownerId
                && types.Contains((int)x.Template.TypeId) && !x.Sold).ToList();

        public List<BidHouseItem> GetBidHouseItemsByOwner(int ownerId) => m_bidHouseItems.Where(x => x.Record.OwnerId == ownerId && !x.Sold).ToList();

        public BidHouseItem GetBidHouseItem(int guid) => m_bidHouseItems.FirstOrDefault(x => x.Guid == guid);

        public long GetAveragePriceForItem(int itemId, bool systemOnly = false)
        {
            var items = m_bidHouseItems.Where(x => x.Template.Id == itemId && !x.Sold && x.Stack != 0 && (!systemOnly || x.IsSystemListing)).Select(x => x.Price / x.Stack).ToArray();

            if (!items.Any())
                return 0;

            return (long)Math.Round(items.Average());
        }

        #endregion

        #region Functions

        public event Action<BidHouseItem, BidHouseCategory, bool> ItemAdded;

        public void AddBidHouseItem(BidHouseItem item, bool notify = true)
        {
            m_bidHouseItems.Add(item);

            var category = GetBidHouseCategory(item);
            var newCategory = false;

            if (category == null)
            {
                category = new BidHouseCategory(m_idProvider.Pop(), item);
                m_bidHouseCategories.Add(category);
                AddCategoryIndex(category);

                newCategory = true;
            }

            category.Items.Add(item);

            var handler = ItemAdded;
            if (notify && handler != null)
                handler(item, category, newCategory);
        }

        public event Action<BidHouseItem, BidHouseCategory, bool> ItemRemoved;

        public void RemoveBidHouseItem(BidHouseItem item, bool removeOnly = false)
        {
            if (!item.Sold || removeOnly || item.IsSystemListing)
            {
                WorldServer.Instance.IOTaskPool.AddMessage(
                    () => Database.Delete(item.Record));

                m_bidHouseItems.Remove(item);
            }

            var category = GetBidHouseCategory(item);

            if (category == null)
                return;

            var categoryDeleted = false;

            category.Items.Remove(item);

            if (category.IsEmpty())
            {
                m_bidHouseCategories.Remove(category);
                RemoveCategoryIndex(category);
                categoryDeleted = true;
            }

            if (removeOnly)
                return;

            var handler = ItemRemoved;

            if (handler != null)
                handler(item, category, categoryDeleted);
        }

        public event Action<BidHouseItem, BidHouseCategory> ItemUpdated;

        public void UpdateBidHouseItem(BidHouseItem item)
        {
            var category = GetBidHouseCategory(item);
            var handler = ItemUpdated;

            if (category != null && handler != null)
                handler(item, category);
        }

        #endregion

        public void Save()
        {
            foreach (var item in m_bidHouseItems.Where(item => item.Record.IsDirty))
            {
                item.Save(Database);
            }
        }

        private void AddCategoryIndex(BidHouseCategory category)
        {
            lock (m_categoryIndexLock)
            {
                List<BidHouseCategory> categories;
                if (!m_bidHouseCategoriesByTemplate.TryGetValue(category.TemplateId, out categories))
                {
                    categories = new List<BidHouseCategory>();
                    m_bidHouseCategoriesByTemplate[category.TemplateId] = categories;
                }

                if (!categories.Contains(category))
                    categories.Add(category);
            }
        }

        private void RemoveCategoryIndex(BidHouseCategory category)
        {
            lock (m_categoryIndexLock)
            {
                List<BidHouseCategory> categories;
                if (!m_bidHouseCategoriesByTemplate.TryGetValue(category.TemplateId, out categories))
                    return;

                categories.Remove(category);
                if (categories.Count == 0)
                    m_bidHouseCategoriesByTemplate.Remove(category.TemplateId);
            }
        }
    }

    public class BidHouseItemComparer : IEqualityComparer<BidHouseItem>
    {
        public bool Equals(BidHouseItem x, BidHouseItem y) => x.Effects.CompareEnumerable(y.Effects);

        public int GetHashCode(BidHouseItem obj) => 0;
    }
}

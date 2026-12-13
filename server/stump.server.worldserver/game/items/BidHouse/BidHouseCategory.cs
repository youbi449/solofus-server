using System.Collections.Generic;
using System.Linq;
using Stump.Core.Collections;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Items.BidHouse
{
    public class BidHouseCategory
    {
        public BidHouseCategory(int id, BidHouseItem item)
        {
            Id = id;
            ItemType = (ItemTypeEnum)item.Template.TypeId;
            TemplateId = item.Template.Id;
            Effects = item.Effects;
            ItemLevel = (int)item.Template.Level;
            Items = new ConcurrentList<BidHouseItem>();
        }

        public int Id
        {
            get;
            private set;
        }

        public int TemplateId
        {
            get;
            private set;
        }

        public ItemTypeEnum ItemType
        {
            get;
            private set;
        }

        public int ItemLevel
        {
            get;
            private set;
        }

        public List<EffectBase> Effects
        {
            get;
            private set;
        }

        public ConcurrentList<BidHouseItem> Items
        {
            get;
        }

        #region Functions

        public List<BidHouseItem> GetItems(bool systemOnly = false)
        {
            var items = new List<BidHouseItem>();

            foreach (var quantity in BidHouseManager.Quantities)
            {
                var item = Items.OrderBy(x => x.Price).FirstOrDefault(x => x.Stack == quantity && !x.Sold && (!systemOnly || x.IsSystemListing));
                if (item == null)
                    continue;

                items.Add(item);
            }

            return items;
        }

        public IEnumerable<ulong> GetPrices(bool systemOnly = false)
        {
            var prices = new List<ulong>();

            foreach (var item in BidHouseManager.Quantities.Select(quantity => Items.Where(x => x.Stack == quantity && !x.Sold && (!systemOnly || x.IsSystemListing))
                .OrderBy(x => x.Price).FirstOrDefault()))
            {
                prices.Add(item != null ? (ulong)item.Price : 0);
            }

            return prices;
        }

        public BidHouseItem GetItem(uint quantity, long price, bool systemOnly = false) => Items.FirstOrDefault(x => x.Stack == quantity && x.Price == price && !x.Sold && (!systemOnly || x.IsSystemListing));

        public bool IsValidForThisCategory(BidHouseItem item) => item.Template.Id == TemplateId && Effects.CompareEnumerable(item.Effects);

        public bool IsEmpty(bool systemOnly = false) => !Items.Any(x => !x.Sold && (!systemOnly || x.IsSystemListing));

        #endregion

        #region Network

        public BidExchangerObjectInfo GetBidExchangerObjectInfo(bool systemOnly = false)
        {
            return new BidExchangerObjectInfo((uint)Id, (uint)TemplateId, (int)ItemType, Effects.Select(x => x.GetObjectEffect()).ToArray(), GetPrices(systemOnly).ToArray());
        }

        #endregion
    }
}

using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.Templates;

namespace Stump.Server.WorldServer.Game.Exchanges.Craft.Runes
{
    public class RuneDecraftHistory
    {
        private readonly Queue<Entry> m_entries = new Queue<Entry>();
        private readonly Dictionary<int, int> m_itemCounts = new Dictionary<int, int>();
        private readonly Dictionary<BandKey, Dictionary<int, int>> m_bandItemCounts = new Dictionary<BandKey, Dictionary<int, int>>();

        public void Add(ItemTemplate item, int limit)
        {
            var entry = new Entry(item.Id, (ItemTypeEnum)item.TypeId, GetLevelBand(item));
            m_entries.Enqueue(entry);

            Increment(m_itemCounts, entry.ItemId);

            Dictionary<int, int> itemCountsInBand;
            if (!m_bandItemCounts.TryGetValue(entry.BandKey, out itemCountsInBand))
            {
                itemCountsInBand = new Dictionary<int, int>();
                m_bandItemCounts.Add(entry.BandKey, itemCountsInBand);
            }

            Increment(itemCountsInBand, entry.ItemId);

            while (m_entries.Count > limit)
                RemoveOldest();
        }

        public int GetOccurence(ItemTemplate item)
        {
            int count;
            return m_itemCounts.TryGetValue(item.Id, out count) ? count : 0;
        }

        public int GetDistinctItemsInBand(ItemTypeEnum type, int levelBand)
        {
            Dictionary<int, int> itemCountsInBand;
            return m_bandItemCounts.TryGetValue(new BandKey(type, levelBand), out itemCountsInBand)
                ? itemCountsInBand.Count
                : 0;
        }

        public static int GetLevelBand(ItemTemplate item)
        {
            return (int)(item.Level / 20);
        }

        private void RemoveOldest()
        {
            var entry = m_entries.Dequeue();
            Decrement(m_itemCounts, entry.ItemId);

            Dictionary<int, int> itemCountsInBand;
            if (m_bandItemCounts.TryGetValue(entry.BandKey, out itemCountsInBand))
            {
                Decrement(itemCountsInBand, entry.ItemId);
                if (!itemCountsInBand.Any())
                    m_bandItemCounts.Remove(entry.BandKey);
            }
        }

        private static void Increment(IDictionary<int, int> counts, int key)
        {
            if (counts.ContainsKey(key))
                counts[key]++;
            else
                counts.Add(key, 1);
        }

        private static void Decrement(IDictionary<int, int> counts, int key)
        {
            if (!counts.ContainsKey(key))
                return;

            counts[key]--;
            if (counts[key] <= 0)
                counts.Remove(key);
        }

        private struct Entry
        {
            public Entry(int itemId, ItemTypeEnum type, int levelBand)
            {
                ItemId = itemId;
                BandKey = new BandKey(type, levelBand);
            }

            public int ItemId
            {
                get;
            }

            public BandKey BandKey
            {
                get;
            }
        }

        private struct BandKey
        {
            public BandKey(ItemTypeEnum type, int levelBand)
            {
                Type = type;
                LevelBand = levelBand;
            }

            public ItemTypeEnum Type
            {
                get;
            }

            public int LevelBand
            {
                get;
            }
        }
    }
}

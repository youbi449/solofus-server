using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Items.Player
{
    public class HavenBagChest : ItemsStorage<HavenBagChestItem>
    {
        public const int InitialMaxWeight = 3000;
        public const int MaxProgressionWeight = 10000;

        public HavenBagChest(Character owner)
        {
            Owner = owner;
        }

        public Character Owner
        {
            get;
        }

        public int MaxWeight => GetMaxWeight(BountyContractCompletionService.CountTotal(Owner.Id));

        public int Weight => Items.Values.Sum(item => item.Weight);

        public void LoadRecord()
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();
            Items = WorldServer.Instance.DBAccessor.Database.Query<HavenBagChestItemRecord>(
                string.Format(HavenBagChestItemRelator.FetchByOwner, Owner.Id))
                .ToDictionary(item => item.Id, item => new HavenBagChestItem(Owner, item));
        }

        public HavenBagChestItem StoreItem(BasePlayerItem item, int amount, bool sendMessage)
        {
            return StoreItem(item, amount, sendMessage, MaxWeight);
        }

        private HavenBagChestItem StoreItem(BasePlayerItem item, int amount, bool sendMessage, int maxWeight)
        {
            if (!Owner.Inventory.HasItem(item) || amount <= 0 || item.IsLinkedToPlayer() || item.IsEquiped())
                return null;

            amount = Math.Min(amount, (int)item.Stack);
            amount = LimitStorageQuantity(Weight, (int)item.Template.RealWeight, amount, maxWeight);
            if (amount <= 0)
                return null;

            Owner.Inventory.RemoveItem(item, amount, sendMessage: sendMessage);
            var storedItem = AddItem(ItemManager.Instance.CreateHavenBagChestItem(Owner, item, amount), sendMessage);
            if (sendMessage && storedItem != null)
                SendExchangeWeight();

            return storedItem;
        }

        public BasePlayerItem TakeItemBack(HavenBagChestItem item, int amount, bool sendMessage)
        {
            if (item == null || !HasItem(item) || amount <= 0)
                return null;

            amount = Math.Min(amount, (int)item.Stack);
            amount = Owner.Inventory.GetMaxAddableQuantity(item.Template, amount);
            if (amount <= 0)
                return null;

            RemoveItem(item, amount, sendMessage: sendMessage);

            var playerItem = ItemManager.Instance.CreatePlayerItem(Owner, item.Template, amount, new List<EffectBase>(item.Effects));
            var returnedItem = Owner.Inventory.AddItem(playerItem, sendMessage);
            if (sendMessage && returnedItem != null)
                SendExchangeWeight();

            return returnedItem;
        }

        public bool StoreItems(IEnumerable<int> guids, bool all, bool existing)
        {
            var storedItems = new List<HavenBagChestItem>();
            var deletedItems = new List<BasePlayerItem>();
            var modifiedItems = new List<BasePlayerItem>();
            var maxWeight = MaxWeight;

            foreach (var item in SelectInventoryItems(guids, all, existing))
            {
                var storedItem = StoreItem(item, (int)item.Stack, false, maxWeight);
                if (storedItem == null)
                    continue;

                storedItems.Add(storedItem);
                var wasRemovedFromInventory = !Owner.Inventory.HasItem(item);
                if (wasRemovedFromInventory)
                    deletedItems.Add(item);
                else
                    modifiedItems.Add(item);
            }

            if (deletedItems.Count > 0)
                InventoryHandler.SendObjectsDeletedMessage(Owner.Client, deletedItems.Select(item => item.Guid));
            if (modifiedItems.Count > 0)
                InventoryHandler.SendObjectsQuantityMessage(Owner.Client,
                    modifiedItems.Select(item => new ObjectItemQuantity((uint)item.Guid, (uint)item.Stack)));
            if (storedItems.Count > 0)
                InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client, storedItems);

            foreach (var item in deletedItems)
                Owner.Shortcuts.MarkItemShortcutUnavailable(item);

            InventoryHandler.SendInventoryWeightMessage(Owner.Client);
            SendExchangeWeight();
            return true;
        }

        public bool TakeItemsBack(IEnumerable<int> guids, bool all, bool existing)
        {
            var addedItems = new List<BasePlayerItem>();
            var modifiedItems = new List<BasePlayerItem>();
            var deletedItems = new List<HavenBagChestItem>();
            var updatedItems = new List<HavenBagChestItem>();

            foreach (var item in SelectChestItems(guids, all, existing))
            {
                var previousInventoryItem = Owner.Inventory.TryGetItem(item.Template, item.Effects);
                var returnedItem = TakeItemBack(item, (int)item.Stack, false);
                if (returnedItem == null)
                    continue;

                if (!HasItem(item))
                    deletedItems.Add(item);
                else
                    updatedItems.Add(item);

                if (previousInventoryItem == null)
                    addedItems.Add(returnedItem);
                else
                    modifiedItems.Add(returnedItem);
            }

            if (deletedItems.Count > 0)
                InventoryHandler.SendStorageObjectsRemoveMessage(Owner.Client, deletedItems.Select(item => item.Guid));
            if (updatedItems.Count > 0)
                InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client, updatedItems);
            if (addedItems.Count > 0)
                InventoryHandler.SendObjectsAddedMessage(Owner.Client, addedItems.Select(item => item.GetObjectItem()));
            if (modifiedItems.Count > 0)
                InventoryHandler.SendObjectsQuantityMessage(Owner.Client,
                    modifiedItems.Select(item => new ObjectItemQuantity((uint)item.Guid, (uint)item.Stack)));

            foreach (var item in addedItems.Concat(modifiedItems))
                Owner.Shortcuts.RebindUnavailableItemShortcut(item);

            InventoryHandler.SendInventoryWeightMessage(Owner.Client);
            SendExchangeWeight();
            return true;
        }

        private IEnumerable<BasePlayerItem> SelectInventoryItems(IEnumerable<int> guids, bool all, bool existing)
        {
            if (all)
                return Owner.Inventory.ToArray();

            if (existing)
            {
                var existingTemplates = new HashSet<int>(Items.Values.Select(item => item.Template.Id));
                return Owner.Inventory.Where(item => existingTemplates.Contains(item.Template.Id)).ToArray();
            }

            var guidSet = guids as HashSet<int> ?? new HashSet<int>(guids);
            return Owner.Inventory.Where(item => guidSet.Contains(item.Guid)).ToArray();
        }

        private IEnumerable<HavenBagChestItem> SelectChestItems(IEnumerable<int> guids, bool all, bool existing)
        {
            if (all)
                return Items.Values.ToArray();

            if (existing)
            {
                var existingTemplates = new HashSet<int>(Owner.Inventory.Select(item => item.Template.Id));
                return Items.Values.Where(item => existingTemplates.Contains(item.Template.Id)).ToArray();
            }

            var guidSet = guids as HashSet<int> ?? new HashSet<int>(guids);
            return Items.Values.Where(item => guidSet.Contains(item.Guid)).ToArray();
        }

        private void SendExchangeWeight()
        {
            InventoryHandler.SendExchangeWeightMessage(Owner.Client, (uint)Weight, (uint)MaxWeight);
        }

        internal static int LimitStorageQuantity(int currentWeight, int itemWeight, int requestedQuantity,
            int maxWeight = InitialMaxWeight)
        {
            if (requestedQuantity <= 0 || itemWeight <= 0)
                return Math.Max(0, requestedQuantity);

            var availableWeight = Math.Max(0, Math.Max(0, maxWeight) - Math.Max(0, currentWeight));
            return Math.Min(requestedQuantity, availableWeight / itemWeight);
        }

        public static int GetMaxWeight(int completedBounties)
        {
            var safeCompletedBounties = Math.Max(0, completedBounties);
            if (safeCompletedBounties >= 300)
                return MaxProgressionWeight;
            if (safeCompletedBounties >= 150)
                return 7500;
            if (safeCompletedBounties >= 60)
                return 5500;
            if (safeCompletedBounties >= 20)
                return 4000;

            return InitialMaxWeight;
        }

        protected override void OnItemAdded(HavenBagChestItem item, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectUpdateMessage(Owner.Client, item);

            base.OnItemAdded(item, sendMessage);
        }

        protected override void OnItemRemoved(HavenBagChestItem item, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectRemoveMessage(Owner.Client, item);

            base.OnItemRemoved(item, sendMessage);
        }

        protected override void OnItemStackChanged(HavenBagChestItem item, int difference, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectUpdateMessage(Owner.Client, item);
            base.OnItemStackChanged(item, difference, sendMessage);
        }
    }
}

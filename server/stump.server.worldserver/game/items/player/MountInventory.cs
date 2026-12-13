using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Attributes;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Handlers.Inventory;
using Stump.DofusProtocol.Types;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Items.Player
{
    public class MountInventory : ItemsStorage<MountItem>
    {
        public MountInventory(Character character)
        {
            Owner = character;
        }

        public void LoadRecord()
        {
            Items = WorldServer.Instance.DBAccessor.Database.Query<MountItemRecord>(string.Format(MountItemRelator.FetchByOwner,
                    Owner.EquippedMount.Id)).ToDictionary(x => x.Id, x => new MountItem(Owner, x));
        }

        public Character Owner
        {
            get;
        }

        public override ulong Kamas
        {
            get { return Owner.Client.WorldAccount.BankKamas; }
            protected set { Owner.Client.WorldAccount.BankKamas = value; }
        }

        public MountItem StoreItem(BasePlayerItem item, int amount, bool sendMessage)
        {
            if (!Owner.Inventory.HasItem(item) || amount <= 0)
                return null;

            if (item.IsLinkedToPlayer())
                return null;

            if (item.IsEquiped())
                return null;

            if (amount > item.Stack)
                amount = (int)item.Stack;

            Owner.Inventory.RemoveItem(item, amount, sendMessage: sendMessage);

            var mountItem = ItemManager.Instance.CreateMountItem(Owner, item, amount);
            mountItem = AddItem(mountItem, sendMessage);

            return mountItem;
        }

        public bool StoreItems(IEnumerable<int> guids, bool all, bool existing)
        {
            var mountItems = new List<MountItem>();
            var deletedItems = new List<BasePlayerItem>();
            var modifiedItems = new List<BasePlayerItem>();

            foreach (var item in SelectInventoryItems(guids, all, existing))
            {
                var mountItem = StoreItem(item, (int)item.Stack, false);
                if (mountItem == null)
                    continue;

                mountItems.Add(mountItem);
                var wasRemovedFromInventory = !Owner.Inventory.HasItem(item);
                if (wasRemovedFromInventory)
                    deletedItems.Add(item);
                else
                    modifiedItems.Add(item);
            }

            if (deletedItems.Count > 0)
                InventoryHandler.SendObjectsDeletedMessage(Owner.Client, deletedItems.Select(x => x.Guid));
            if (modifiedItems.Count > 0)
                InventoryHandler.SendObjectsQuantityMessage(Owner.Client,
                    modifiedItems.Select(x => new ObjectItemQuantity((uint)x.Guid, (uint)x.Stack)));
            if (mountItems.Count > 0)
                InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client, mountItems);

            foreach (var item in deletedItems)
                Owner.Shortcuts.MarkItemShortcutUnavailable(item);

            InventoryHandler.SendInventoryWeightMessage(Owner.Client);

            return true;
        }

        public bool StoreKamas(ulong kamas)
        {
            if (kamas < 0)
                return false;

            if (Owner.Inventory.Kamas < kamas)
                kamas = Owner.Inventory.Kamas;

            Owner.Inventory.SetKamas(Owner.Inventory.Kamas - kamas);
            AddKamas(kamas);
            return true;
        }

        public BasePlayerItem TakeItemBack(MountItem item, int amount, bool sendMessage)
        {
            if (amount < 0)
                throw new ArgumentException("amount < 0", "amount");

            if (item == null)
                return null;

            if (!HasItem(item))
                return null;

            if (amount > item.Stack)
                amount = (int)item.Stack;

            amount = Owner.Inventory.GetMaxAddableQuantity(item.Template, amount);
            if (amount <= 0)
                return null;

            RemoveItem(item, amount, sendMessage: sendMessage);

            var playerItem = ItemManager.Instance.CreatePlayerItem(Owner, item.Template, amount, new List<EffectBase>(item.Effects));
            playerItem = Owner.Inventory.AddItem(playerItem, sendMessage);

            return playerItem;
        }

        public bool TakeItemsBack(IEnumerable<int> guids, bool all, bool existing)
        {
            var addedItems = new List<BasePlayerItem>();
            var modifiedItems = new List<BasePlayerItem>();
            var deletedItems = new List<MountItem>();
            var updatedItems = new List<MountItem>();

            foreach (var item in SelectMountItems(guids, all, existing))
            {
                var previousInventoryItem = Owner.Inventory.TryGetItem(item.Template, item.Effects);
                var newItem = TakeItemBack(item, (int)item.Stack, false);
                if (newItem == null)
                    continue;

                if (!HasItem(item))
                    deletedItems.Add(item);
                else
                    updatedItems.Add(item);

                if (previousInventoryItem == null)
                    addedItems.Add(newItem);
                else
                    modifiedItems.Add(newItem);
            }

            if (deletedItems.Count > 0)
                InventoryHandler.SendStorageObjectsRemoveMessage(Owner.Client, deletedItems.Select(x => x.Guid));
            if (updatedItems.Count > 0)
                InventoryHandler.SendStorageObjectsUpdateMessage(Owner.Client, updatedItems);
            if (addedItems.Count > 0)
                InventoryHandler.SendObjectsAddedMessage(Owner.Client, addedItems.Select(x => x.GetObjectItem()));
            if (modifiedItems.Count > 0)
                InventoryHandler.SendObjectsQuantityMessage(Owner.Client,
                    modifiedItems.Select(x => new ObjectItemQuantity((uint)x.Guid, (uint)x.Stack)));

            foreach (var item in addedItems.Concat(modifiedItems))
                Owner.Shortcuts.RebindUnavailableItemShortcut(item);

            InventoryHandler.SendInventoryWeightMessage(Owner.Client);

            return true;
        }

        public bool TakeKamas(ulong kamas)
        {
            if (kamas < 0)
                return false;

            if (kamas > Kamas)
                kamas = Kamas;

            SubKamas(kamas);
            Owner.Inventory.AddKamas(kamas);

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

        private IEnumerable<MountItem> SelectMountItems(IEnumerable<int> guids, bool all, bool existing)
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

        protected override void OnItemAdded(MountItem item, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectUpdateMessage(Owner.Client, item);

            base.OnItemAdded(item, sendMessage);
        }

        protected override void OnItemRemoved(MountItem item, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectRemoveMessage(Owner.Client, item);

            base.OnItemRemoved(item, sendMessage);
        }

        protected override void OnItemStackChanged(MountItem item, int difference, bool sendMessage = true)
        {
            if (sendMessage)
                InventoryHandler.SendStorageObjectUpdateMessage(Owner.Client, item);

            base.OnItemStackChanged(item, difference, sendMessage);
        }

        protected override void OnKamasAmountChanged(ulong amount)
        {
            InventoryHandler.SendStorageKamasUpdateMessage(Owner.Client, Kamas);

            base.OnKamasAmountChanged(amount);
        }
    }
}

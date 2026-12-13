using System.Collections.Generic;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Exchanges.HavenBag
{
    public class HavenBagChestCustomer : Exchanger, IStorageCustomer
    {
        public HavenBagChestCustomer(Character character, HavenBagChestDialog dialog)
            : base(dialog)
        {
            Character = character;
        }

        public Character Character
        {
            get;
        }

        public override bool MoveItem(uint id, int quantity)
        {
            if (quantity > 0)
            {
                var item = Character.Inventory.TryGetItem((int)id);
                return item != null && Character.HavenBagChest.StoreItem(item, quantity, true) != null;
            }

            if (quantity >= 0)
                return false;

            var itemInChest = Character.HavenBagChest.TryGetItem((int)id);
            var returnedItem = Character.HavenBagChest.TakeItemBack(itemInChest, -quantity, true);
            if (returnedItem == null)
                return false;

            Character.Shortcuts.RebindUnavailableItemShortcut(returnedItem);
            return true;
        }

        public override bool SetKamas(long amount)
        {
            return false;
        }

        public void MoveItems(bool store, IEnumerable<uint> guids, bool all, bool existing)
        {
            var itemGuids = new List<int>();
            foreach (var guid in guids)
                itemGuids.Add((int)guid);

            if (store)
                Character.HavenBagChest.StoreItems(itemGuids, all, existing);
            else
                Character.HavenBagChest.TakeItemsBack(itemGuids, all, existing);
        }

        public StorageWithdrawalResult WithdrawQuantities(IReadOnlyList<StorageQuantityRequest> requests)
        {
            return StorageQuantityWithdrawal.Execute(
                requests,
                GetWithdrawalStack,
                () => (long)Character.Inventory.WeightTotal - Character.Inventory.Weight,
                ApplyWithdrawalPlan);
        }

        public void NotifyWithdrawalOutcome(StorageWithdrawalResult result)
        {
            StorageWithdrawalNotifier.Notify(Character, result, GetStackInfo);
        }

        private (string name, long unitWeight) GetStackInfo(uint itemGuid)
        {
            var item = Character.HavenBagChest.TryGetItem((int)itemGuid);
            if (item == null || item.Template == null)
                return (null, 0);

            return (item.Template.Name, item.Template.RealWeight);
        }

        private StorageWithdrawalStack GetWithdrawalStack(uint itemGuid)
        {
            var item = Character.HavenBagChest.TryGetItem((int)itemGuid);
            return item?.Template == null
                ? null
                : new StorageWithdrawalStack(
                    itemGuid,
                    item.Template.Id,
                    item.Stack,
                    item.Template.RealWeight);
        }

        private bool ApplyWithdrawalPlan(IReadOnlyList<StorageQuantityRequest> plan)
        {
            foreach (var request in plan)
            {
                if (!MoveItem(request.ItemGuid, -request.Quantity))
                    return false;
            }

            return true;
        }
    }
}

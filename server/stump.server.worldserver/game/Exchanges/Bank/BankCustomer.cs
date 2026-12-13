using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Exchanges.Bank
{
    public class BankCustomer : Exchanger, IStorageCustomer
    {
        public BankCustomer(Character character, BankDialog dialog)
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

                return item != null && Character.Bank.StoreItem(item, quantity, true) != null;
            }

            if (quantity >= 0)
                return false;

            var deleteItem = Character.Bank.TryGetItem((int)id);
            var returnedItem = Character.Bank.TakeItemBack(deleteItem, -quantity, true);
            if (returnedItem == null)
                return false;

            Character.Shortcuts.RebindUnavailableItemShortcut(returnedItem);
            return true;
        }

        public override bool SetKamas(long amount)
        {
            if (amount > 0)
                return Character.Bank.StoreKamas((ulong)amount);

            return amount < 0 && Character.Bank.TakeKamas(-amount);
        }

        public void MoveItems(bool store, IEnumerable<uint> guids, bool all, bool existing)
        {
            var guids_ = new List<int>();
            foreach(var id in guids)
            {
                guids_.Add((int)id);
            }
            if (store)
                Character.Bank.StoreItems(guids_, all, existing);
            else
                Character.Bank.TakeItemsBack(guids_, all, existing);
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
            var item = Character.Bank.TryGetItem((int)itemGuid);
            if (item == null || item.Template == null)
                return (null, 0);

            return (item.Template.Name, item.Template.RealWeight);
        }

        private StorageWithdrawalStack GetWithdrawalStack(uint itemGuid)
        {
            var item = Character.Bank.TryGetItem((int)itemGuid);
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

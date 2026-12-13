using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Exchanges.HavenBag
{
    public class HavenBagChestDialog : IExchange
    {
        public HavenBagChestDialog(Character character)
        {
            Customer = new HavenBagChestCustomer(character, this);
        }

        public Character Character => Customer.Character;

        public HavenBagChestCustomer Customer
        {
            get;
        }

        public ExchangeTypeEnum ExchangeType => ExchangeTypeEnum.HAVENBAG;

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_EXCHANGE;

        public void Open()
        {
            InventoryHandler.SendExchangeStartedWithStorageMessage(Character.Client, ExchangeType, Character.HavenBagChest.MaxWeight);
            InventoryHandler.SendStorageInventoryContentMessage(Character.Client, Character.HavenBagChest);
            InventoryHandler.SendExchangeWeightMessage(Character.Client,
                (uint)Character.HavenBagChest.Weight,
                (uint)Character.HavenBagChest.MaxWeight);
            Character.SetDialoger(Customer);
        }

        public void Close()
        {
            InventoryHandler.SendExchangeLeaveMessage(Character.Client, DialogType, false);
            Character.ResetDialog();
            InventoryHandler.SendRecipeBankSnapshotMessage(Character);
        }
    }
}

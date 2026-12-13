using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Exchanges;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Guilds.Chest
{
    public class GuildChestCustomer : Exchanger
    {
        public GuildChestCustomer(Character character, GuildChest chest, GuildChestDialog dialog)
            : base(dialog)
        {
            Character = character;
            Chest = chest;
        }

        public Character Character { get; }

        public GuildChest Chest { get; }

        public override bool MoveItem(uint id, int quantity)
        {
            if (quantity > 0)
                return Chest.Deposit(Character, (int)id, quantity);
            if (quantity < 0)
                return Chest.Withdraw(Character, (int)id, -quantity);
            return false;
        }

        /// <summary>Dans la fenetre de deblocage, ExchangeObjectMoveKama verse des kamas au prochain onglet.</summary>
        public override bool SetKamas(long amount)
        {
            return amount > 0 && Chest.Contribute(Character, amount) > 0;
        }
    }

    public class GuildChestDialog : IExchange
    {
        public GuildChestDialog(Character character, GuildChest chest)
        {
            Character = character;
            Chest = chest;
            Customer = new GuildChestCustomer(character, chest, this);
        }

        public Character Character { get; }

        public GuildChest Chest { get; }

        public GuildChestCustomer Customer { get; }

        public ExchangeTypeEnum ExchangeType => (ExchangeTypeEnum)GuildChest.ClientExchangeType;

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_EXCHANGE;

        public void Open()
        {
            if (!Chest.Open(Character, 1))
                return;

            Character.SetDialoger(Customer);
        }

        public void Close()
        {
            Chest.Leave(Character);
            InventoryHandler.SendExchangeLeaveMessage(Character.Client, DialogType, false);
            Character.ResetDialog();
            InventoryHandler.SendRecipeBankSnapshotMessage(Character);
        }
    }
}

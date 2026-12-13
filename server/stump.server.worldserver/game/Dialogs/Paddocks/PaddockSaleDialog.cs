using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps.Paddocks;
using Stump.Server.WorldServer.Handlers.Dialogs;

namespace Stump.Server.WorldServer.Game.Dialogs.Paddocks
{
    /// <summary>Fenêtre d'achat (Sell faux) ou de vente (Sell vrai) d'un enclos, ouverte depuis sa porte.</summary>
    public class PaddockSaleDialog : IDialog
    {
        public PaddockSaleDialog(Character character, Paddock paddock, bool sellMode)
        {
            Character = character;
            Paddock = paddock;
            SellMode = sellMode;
        }

        public Character Character { get; }

        public Paddock Paddock { get; }

        public bool SellMode { get; }

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_PURCHASABLE;

        public void Open()
        {
            Character.SetDialog(this);
            Character.Client.Send(Paddock.GetPaddockPropertiesMessage());
            var price = Paddock.Price > 0 ? Paddock.Price : Paddock.DefaultPrice;
            Character.Client.Send(new PaddockSellBuyDialogMessage(SellMode, (uint)(Paddock.Guild?.Id ?? 0), (ulong)price));
        }

        public void Close()
        {
            Character.CloseDialog(this);
            DialogHandler.SendLeaveDialogMessage(Character.Client, DialogType);
        }
    }
}

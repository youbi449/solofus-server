using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Database.Houses;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Houses;
using Stump.Server.WorldServer.Handlers.Dialogs;

namespace Stump.Server.WorldServer.Game.Dialogs.Houses
{
    /// <summary>Fenêtre d'achat (BuyOrSell vrai) ou de vente (faux) d'une maison, ouverte depuis sa porte.</summary>
    public class HouseDialog : IDialog
    {
        public HouseDialog(Character character, HouseRecord house, bool buy)
        {
            Character = character;
            House = house;
            Buy = buy;
        }

        public Character Character { get; }

        public HouseRecord House { get; }

        public bool Buy { get; }

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_PURCHASABLE;

        public void Open()
        {
            Character.SetDialog(this);
            var price = Buy ? House.Price : (House.Price > 0 ? House.Price : HouseManager.DefaultPrice(House.ModelId));
            Character.Client.Send(new PurchasableDialogMessage(Buy, false, House.Id, House.Id, (ulong)price));
        }

        public void Close()
        {
            Character.CloseDialog(this);
            DialogHandler.SendLeaveDialogMessage(Character.Client, DialogType);
        }
    }
}

using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Dialogs.Houses;
using Stump.Server.WorldServer.Game.Houses;

namespace Stump.Server.WorldServer.Handlers.Houses
{
    /// <summary>Achat et vente d'une maison depuis la fenêtre ouverte par sa porte.</summary>
    public class HouseHandler : WorldHandlerContainer
    {
        [WorldHandler(HouseBuyRequestMessage.Id)]
        public static void HandleHouseBuyRequestMessage(WorldClient client, HouseBuyRequestMessage message)
        {
            var dialog = client.Character.Dialog as HouseDialog;
            if (dialog == null || !dialog.Buy)
                return;

            HouseManager.Instance.Buy(client.Character, dialog.House, message.ProposedPrice);
            dialog.Close();
        }

        [WorldHandler(HouseSellRequestMessage.Id)]
        public static void HandleHouseSellRequestMessage(WorldClient client, HouseSellRequestMessage message)
        {
            var dialog = client.Character.Dialog as HouseDialog;
            if (dialog == null || dialog.Buy || dialog.House.Id != message.InstanceId)
                return;

            HouseManager.Instance.Sell(client.Character, dialog.House, message.Amount, message.ForSale);
            dialog.Close();
        }
    }
}

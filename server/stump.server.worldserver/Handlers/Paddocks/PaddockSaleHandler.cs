using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Dialogs.Paddocks;

namespace Stump.Server.WorldServer.Handlers.Paddocks
{
    /// <summary>Achat et vente d'un enclos depuis la fenêtre ouverte par sa porte.</summary>
    public class PaddockSaleHandler : WorldHandlerContainer
    {
        [WorldHandler(PaddockBuyRequestMessage.Id)]
        public static void HandlePaddockBuyRequestMessage(WorldClient client, PaddockBuyRequestMessage message)
        {
            var dialog = client.Character.Dialog as PaddockSaleDialog;
            if (dialog == null || dialog.SellMode)
                return;

            var paddock = dialog.Paddock;
            var price = (ulong)paddock.Price;
            var bought = paddock.Buy(client.Character, message.ProposedPrice);
            client.Send(new PaddockBuyResultMessage(paddock.Id, bought, price));
            dialog.Close();
        }

        [WorldHandler(PaddockSellRequestMessage.Id)]
        public static void HandlePaddockSellRequestMessage(WorldClient client, PaddockSellRequestMessage message)
        {
            var dialog = client.Character.Dialog as PaddockSaleDialog;
            if (dialog == null || !dialog.SellMode)
                return;

            dialog.Paddock.Sell(client.Character, message.Price, message.ForSale);
            dialog.Close();
        }
    }
}

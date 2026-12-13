using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.BidHouse;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Items.ServerMarket;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Exchanges.BidHouse
{
    public class BidHouseExchanger : Exchanger
    {
        public BidHouseExchanger(Character character, BidHouseExchange exchange)
            : base(exchange)
        {
            Character = character;
        }

        public Character Character
        {
            get;
            private set;
        }

        public override bool MoveItem(uint id, int quantity)
        {
            var item = BidHouseManager.Instance.GetBidHouseItem((int)id);

            if (item == null)
                return false;

            BidHouseManager.Instance.RemoveBidHouseItem(item);

            var newItem = ItemManager.Instance.CreatePlayerItem(Character, item.Template, (int)item.Stack,
                                                                       item.Effects);

            Character.Inventory.AddItem(newItem);

            InventoryHandler.SendExchangeBidHouseItemRemoveOkMessage(Character.Client, item.Guid);

            return true;
        }

        public bool MovePricedItem(uint id, int quantity, long price)
        {
            if (!BidHouseManager.Quantities.Contains(quantity))
                return false;

            var item = Character.Inventory.TryGetItem((int)id);

            if (item == null)
                return false;

            //if (item.IsLinkedToPlayer() || item.IsLinkedToAccount())
            //    return false;

            if (item.Template.Level > ((BidHouseExchange)Dialog).MaxItemLevel)
                return false;

            if (BidHouseManager.Instance.GetBidHouseItems(Character.Account.Id, ((BidHouseExchange)Dialog).Types).Count() >= Character.Level)
                return false;

            if (quantity > item.Stack)
                quantity = (int)item.Stack;

            ulong tax = (ulong)Math.Round((price * BidHouseManager.TaxPercent) / 100);

            if (Character.Kamas < (ulong)tax)
            {
                //Vous ne disposez pas d'assez de kamas pour acquiter la taxe de mise en vente...
                Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 57);
                return false;
            }

            Character.Inventory.SubKamas(tax);
            var priceHint = GetListingPriceHint(item, quantity, price);

            var bidItem = BidHouseManager.Instance.CreateBidHouseItem(Character, item, quantity, price);
            BidHouseManager.Instance.AddBidHouseItem(bidItem);

            Character.Inventory.RemoveItem(item, quantity);

            InventoryHandler.SendExchangeBidHouseItemAddOkMessage(Character.Client, bidItem.GetObjectItemToSellInBid());
            if (!string.IsNullOrEmpty(priceHint))
                Character.SendServerMessage(priceHint);

            return true;
        }

        private string GetListingPriceHint(BasePlayerItem item, int quantity, long totalPrice)
        {
            if (item?.Template?.Type == null || quantity <= 0 || totalPrice <= 0)
                return null;

            var hasActiveServerBuy = ServerMarketQuoteService.TryGetServerBuyOffer(item, quantity, out var hiddenUnitPrice, out _);
            if (!hasActiveServerBuy &&
                !ServerMarketQuoteService.TryGetHiddenServerBuyReferencePrice(item.Template.Id, out hiddenUnitPrice))
            {
                hiddenUnitPrice = BidHouseManager.Instance.GetAveragePriceForItem(item.Template.Id);
                if (hiddenUnitPrice <= 0)
                    return "Je n'arrive pas a sentir le marche pour ce lot. C'est un pari.";
            }

            long referenceTotal = hiddenUnitPrice * quantity;
            double ratio = (double)totalPrice / referenceTotal;
            var chance = ServerMarketPricing.ComputePlayerListingAcceptanceChance(totalPrice, referenceTotal);

            if (!hasActiveServerBuy)
            {
                if (ratio <= 1.25)
                    return "Le prix est lisible, mais le marche serveur semble peu interesse par ce lot pour le moment.";

                return "Wow... le marche serveur semble peu interesse, et ce prix n'aide pas vraiment.";
            }

            if (ratio < 0.45)
                return "Le prix est tres bas pour ce lot. Ca attire l'oeil, mais ca parait suspect.";
            if (ratio < 0.75)
                return "Le prix est bas pour ce lot. Ca peut partir, mais ce n'est pas garanti.";
            if (ratio <= 1.25)
                return "Le prix semble dans une tranche raisonnable pour ce lot.";
            if (ratio <= 1.85)
                return "C'est un peu ambitieux pour ce lot, mais pas impossible.";

            if (chance <= ServerMarketPricing.MinPlayerListingAcceptanceChance * 2)
                return "Wow... je doute vraiment que quelqu'un achete ce lot a ce prix-la...";

            return "Wow... je doute que quelqu'un achete a ce prix-la...";
        }

        public bool ModifyItem(uint id, long price)
        {
            var item = BidHouseManager.Instance.GetBidHouseItem((int)id);

            if (item == null)
                return false;

            if (item.Template.Level > ((BidHouseExchange)Dialog).MaxItemLevel)
                return false;

            var diff = (item.Price - price);
            ulong tax = 0;

            tax = (ulong)(diff < 0 ? (int)Math.Round((Math.Abs(diff) * BidHouseManager.TaxPercent) / 100) : (int)Math.Round((Math.Abs(price) * BidHouseManager.TaxModificationPercent) / 100));

            if (Character.Kamas < tax)
            {
                //Vous ne disposez pas d'assez de kamas pour acquiter la taxe de mise en vente...
                Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 57);
                return false;
            }

            Character.Inventory.SubKamas(tax);
            item.Price = price;

            BidHouseManager.Instance.UpdateBidHouseItem(item);

            InventoryHandler.SendExchangeBidHouseItemRemoveOkMessage(Character.Client, item.Guid);
            InventoryHandler.SendExchangeBidHouseItemAddOkMessage(Character.Client, item.GetObjectItemToSellInBid());

            return true;
        }

        public override bool SetKamas(long amount)
        {
            return false;
        }
    }
}

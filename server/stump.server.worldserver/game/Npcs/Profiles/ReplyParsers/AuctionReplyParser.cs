using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Exchanges.BidHouse;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "auction" action type for auction house NPCs (BidBuy/BidSell)
    /// ActionJson format: {"type":"auction", "mode":"buy|sell", "maxItemLevel":X, "actionId":Y}
    /// Opens BidHouseExchange for item trading
    /// Feature: 001-npc-overlay-migration (Phase 7 - T052)
    /// </summary>
    public sealed class AuctionReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "auction", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[AuctionReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                // Parse auction parameters
                var modeToken = actionJson["mode"];
                var maxItemLevelToken = actionJson["maxItemLevel"];
                var actionIdToken = actionJson["actionId"];

                if (modeToken == null || maxItemLevelToken == null)
                {
                    Logger.Error("[AuctionReplyParser] Missing required parameters (mode or maxItemLevel) for character {0}",
                        character.Id);
                    dialog.Close();
                    return;
                }

                var mode = modeToken.ToString().ToLowerInvariant();
                if (mode != "buy" && mode != "sell")
                {
                    Logger.Error("[AuctionReplyParser] Invalid mode '{0}' for character {1}",
                        mode, character.Id);
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(maxItemLevelToken.ToString(), out var maxItemLevel) || maxItemLevel < 0)
                {
                    Logger.Error("[AuctionReplyParser] Invalid maxItemLevel '{0}' for character {1}",
                        maxItemLevelToken, character.Id);
                    dialog.Close();
                    return;
                }

                // ActionId is optional - for legacy fallback
                int? actionId = null;
                if (actionIdToken != null && int.TryParse(actionIdToken.ToString(), out var parsedActionId))
                {
                    actionId = parsedActionId;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    Logger.Error("[AuctionReplyParser] Dialog has no NPC reference for character {0}", character.Id);
                    dialog.Close();
                    return;
                }

                // Load NPC action to get item types (categories)
                // For now, use default empty types (all items allowed)
                var types = Enumerable.Empty<int>();

                if (actionId.HasValue)
                {
                    var npcAction = NpcManager.Instance.GetNpcAction(actionId.Value);
                    if (npcAction is Database.Npcs.Actions.NpcBidBuyAction bidBuyAction)
                    {
                        types = bidBuyAction.Types;
                    }
                    else if (npcAction is Database.Npcs.Actions.NpcBidSellAction bidSellAction)
                    {
                        types = bidSellAction.Types;
                    }
                }

                // Close current NPC dialog
                dialog.Close();

                // Open auction dialog
                // mode == "buy" → isBuyer = true (player buys from auction)
                // mode == "sell" → isBuyer = false (player sells to auction)
                var isBuyer = mode == "buy";
                var exchange = new BidHouseExchange(character, npc, types, maxItemLevel, isBuyer);
                exchange.Open();

                Logger.Debug("[AuctionReplyParser] Opened auction ({0}) for character {1} at NPC {2}, maxLevel={3}",
                    mode, character.Id, npc.Id, maxItemLevel);
            }
            catch (Exception ex)
            {
                Logger.Error("[AuctionReplyParser] Exception executing auction action for character {0}: {1}",
                    character.Id, ex);
                dialog.Close();
            }
        }
    }
}

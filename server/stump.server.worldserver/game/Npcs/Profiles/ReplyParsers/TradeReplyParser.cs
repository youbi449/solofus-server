using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Exchanges;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "trade" action type for trade/exchange NPCs
    /// ActionJson format: {"type":"trade", "kamas":X, "itemIdToGive":Y, "actionId":Z}
    /// Opens NpcTradese dialog for item-to-kamas exchanges
    /// Feature: 001-npc-overlay-migration (Phase 7 - T052)
    /// </summary>
    public sealed class TradeReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "trade", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[TradeReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                // Parse trade parameters
                var kamasToken = actionJson["kamas"];
                var itemIdToGiveToken = actionJson["itemIdToGive"];

                if (kamasToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("trade", "kamas", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(kamasToken.ToString(), out var kamas) || kamas < 0)
                {
                    ReplyParserLogger.LogValidationFailure("trade", $"Invalid kamas '{kamasToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // ItemIdToGive is optional, defaults to 0
                var itemIdToGive = 0;
                if (itemIdToGiveToken != null && int.TryParse(itemIdToGiveToken.ToString(), out var parsedItemId))
                {
                    itemIdToGive = parsedItemId;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    ReplyParserLogger.LogError("trade", character, dialog, "Dialog has no NPC reference");
                    dialog.Close();
                    return;
                }

                // Close current NPC dialog
                dialog.Close();

                // Open trade dialog
                var tradeDialog = new NpcTradese(character, npc, kamas, itemIdToGive);
                tradeDialog.Open();

                // Special popup for orb-to-kamas exchange (itemIdToGive == 30000)
                if (itemIdToGive == 30000)
                {
                    character.OpenPopup("En echangeant vos orbes contre des kamas, faites attention à ne pas être déjà à la limite de 2mm, si c'est le cas rendez vous en banque pour y déposer des kamas ( peut comporter 2mm elle aussi ! )");
                }

                ReplyParserLogger.LogSuccess("trade", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("trade", character, dialog, "Exception during trade execution", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

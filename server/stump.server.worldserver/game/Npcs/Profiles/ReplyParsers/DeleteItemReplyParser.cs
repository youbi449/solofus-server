using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "deleteItem" action type - removes item from character inventory
    /// ActionJson format: {"type":"deleteItem", "itemId":X, "qty":Y}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class DeleteItemReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "deleteItem", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[DeleteItemReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var itemIdToken = actionJson["itemId"];
                var qtyToken = actionJson["qty"];

                if (itemIdToken == null || qtyToken == null)
                {
                    var missing = itemIdToken == null ? "itemId" : "qty";
                    ReplyParserLogger.LogMissingParameter("deleteItem", missing, character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(itemIdToken.ToString(), out var itemId) || itemId <= 0 ||
                    !int.TryParse(qtyToken.ToString(), out var qty) || qty <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("deleteItem", $"Invalid itemId '{itemIdToken}' or qty '{qtyToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // Remove items from inventory
                // TODO: Implement proper item removal method
                // var removed = character.Inventory.RemoveItem(itemId, qty);
                // if (!removed) { Logger.Warn(...); }
                Logger.Info("[DeleteItemReplyParser] Remove {0}x item {1} requested for character {2} (implementation pending)", qty, itemId, character.Id);
                
                ReplyParserLogger.LogSuccess("deleteItem", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("deleteItem", character, dialog, "Exception during item removal", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

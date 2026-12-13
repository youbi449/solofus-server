using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "addItem" action type - adds item to character inventory
    /// ActionJson format: {"type":"addItem", "itemId":X, "qty":Y}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class AddItemReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "addItem", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[AddItemReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var itemIdToken = actionJson["itemId"];
                var qtyToken = actionJson["qty"];

                if (itemIdToken == null || qtyToken == null)
                {
                    var missing = itemIdToken == null ? "itemId" : "qty";
                    ReplyParserLogger.LogMissingParameter("addItem", missing, character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(itemIdToken.ToString(), out var itemId) || itemId <= 0 ||
                    !int.TryParse(qtyToken.ToString(), out var qty) || qty <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("addItem", $"Invalid itemId '{itemIdToken}' or qty '{qtyToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var template = Game.Items.ItemManager.Instance.TryGetTemplate(itemId);
                if (template == null)
                {
                    ReplyParserLogger.LogError("addItem", character, dialog, $"Item template {itemId} not found");
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // Add items to inventory
                character.Inventory.AddItem(template, qty);
                
                ReplyParserLogger.LogSuccess("addItem", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("addItem", character, dialog, "Exception during item addition", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

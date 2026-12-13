using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "shop" action type for vendor/shop NPCs
    /// ActionJson format: {"type":"shop", "shopActionId":X}
    /// Opens NpcShopDialog using existing shop action ID linked to npcs_items table
    /// Feature: 001-npc-overlay-migration (Phase 6 - T041)
    /// </summary>
    public sealed class ShopReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "shop", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[ShopReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var shopActionIdToken = actionJson["shopActionId"];
                if (shopActionIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("shop", "shopActionId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(shopActionIdToken.ToString(), out var shopActionId) || shopActionId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("shop", $"Invalid shopActionId '{shopActionIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    ReplyParserLogger.LogError("shop", character, dialog, "Dialog has no NPC reference");
                    dialog.Close();
                    return;
                }

                // Load shop action from database using legacy ID (temporary bridge)
                // The shop action links to npcs_items table via NpcActionRecord.Id
                var shopAction = NpcManager.Instance.GetNpcAction(shopActionId);
                if (shopAction == null)
                {
                    ReplyParserLogger.LogError("shop", character, dialog, $"Shop action ID {shopActionId} not found");
                    dialog.Close();
                    return;
                }

                // Verify it's actually a shop action
                if (!(shopAction is Database.Npcs.Actions.NpcBuySellAction buySellAction))
                {
                    ReplyParserLogger.LogError("shop", character, dialog, $"Action ID {shopActionId} is not a NpcBuySellAction (Type: {shopAction.GetType().Name})");
                    dialog.Close();
                    return;
                }

                // Close current NPC dialog
                dialog.Close();

                // Execute shop action (opens NpcShopDialog with items from npcs_items)
                buySellAction.Execute(npc, character);

                ReplyParserLogger.LogSuccess("shop", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("shop", character, dialog, "Exception during shop execution", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

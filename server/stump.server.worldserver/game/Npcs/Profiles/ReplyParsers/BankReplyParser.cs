using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Exchanges.Bank;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "bank" action type for bank NPCs
    /// ActionJson format: {"type":"bank"}
    /// Opens BankDialog for character storage access
    /// Feature: 001-npc-overlay-migration (Phase 7 - T048)
    /// </summary>
    public sealed class BankReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "bank", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[BankReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Close current NPC dialog
                dialog.Close();

                // Open bank dialog (no NPC needed, uses character's storage inventory)
                var bankDialog = new BankDialog(character);
                bankDialog.Open();

                ReplyParserLogger.LogSuccess("bank", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("bank", character, dialog, "Failed to open bank", ex);
            }
        }
    }
}

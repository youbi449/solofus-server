using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "spellReset" action type - resets all character spell points for redistribution
    /// ActionJson format: {"type":"spellReset"}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T078)
    /// </summary>
    public sealed class SpellResetReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "spellReset", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[SpellResetReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Calculate total spell points (spent + available)
                var totalSpellPoints = (ushort)(character.Spells.CountSpentBoostPoint() + character.SpellsPoints);
                
                // Forget all spells
                character.Spells.ForgetAllSpells();
                
                // Reset spell points to total
                character.SpellsPoints = totalSpellPoints;
                
                // Refresh character display
                character.RefreshActor();
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("spellReset", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("spellReset", character, dialog, "Exception during spell reset", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

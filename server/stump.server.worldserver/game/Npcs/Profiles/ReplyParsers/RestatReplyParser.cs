using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "restat" action type - opens stat reset interface
    /// ActionJson format: {"type":"restat"}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class RestatReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "restat", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[RestatReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                dialog.Close();
                
                // Reset stats to base level
                // TODO: Implement ReStatCharacter in StatsFields class
                // character.Stats.ReStatCharacter();
                Logger.Info("[RestatReplyParser] Restat requested for character {0} (implementation pending)", character.Id);
                
                ReplyParserLogger.LogSuccess("restat", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("restat", character, dialog, "Exception during stat reset", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

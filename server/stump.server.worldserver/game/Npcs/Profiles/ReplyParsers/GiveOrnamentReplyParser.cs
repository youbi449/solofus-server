using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "giveOrnament" action type - grants ornament to character
    /// ActionJson format: {"type":"giveOrnament", "ornamentId":X}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T077)
    /// </summary>
    public sealed class GiveOrnamentReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "giveOrnament", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[GiveOrnamentReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var ornamentIdToken = actionJson["ornamentId"];
                if (ornamentIdToken == null || !short.TryParse(ornamentIdToken.ToString(), out var ornamentId) || ornamentId <= 0)
                {
                    ReplyParserLogger.LogMissingParameter("giveOrnament", "ornamentId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // Execute logic from legacy GiveOrnamentReply
                character.AddOrnament(ornamentId);
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("giveOrnament", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("giveOrnament", character, dialog, "Exception during ornament grant", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "giveTitle" action type - grants title to character
    /// ActionJson format: {"type":"giveTitle", "titleId":X}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T076)
    /// </summary>
    public sealed class GiveTitleReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "giveTitle", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[GiveTitleReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var titleIdToken = actionJson["titleId"];
                if (titleIdToken == null || !short.TryParse(titleIdToken.ToString(), out var titleId) || titleId <= 0)
                {
                    ReplyParserLogger.LogMissingParameter("giveTitle", "titleId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // Execute logic from legacy GiveTitleReply
                character.AddTitle(titleId);
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("giveTitle", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("giveTitle", character, dialog, "Exception during title grant", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

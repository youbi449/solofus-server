using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "continue" action type for multi-step dialog navigation
    /// ActionJson format: {"type":"continue", "nextSceneKey":"scene_name"}
    /// Loads new scene from NPC profile and updates dialog state
    /// </summary>
    public sealed class ContinueReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "continue", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[ContinueReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var nextSceneKey = actionJson["nextSceneKey"]?.ToString();
                if (string.IsNullOrWhiteSpace(nextSceneKey))
                {
                    ReplyParserLogger.LogMissingParameter("continue", "nextSceneKey", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                // Use new ChangeScene method from NpcDialog (T033)
                dialog.ChangeScene(nextSceneKey);

                ReplyParserLogger.LogSuccess("continue", character, dialog, nextSceneKey);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("continue", character, dialog, "Exception during scene transition", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "talk" action type - opens NPC dialog (default primary action)
    /// ActionJson format: {"type":"talk", "sceneKey":"optional_scene_key"}
    /// Maps to NpcActionTypeEnum.ACTION_TALK (3)
    /// Feature: NPC Primary Actions System
    /// </summary>
    public sealed class TalkReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "talk", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[TalkReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Optional: Navigate to specific scene
                var sceneKey = actionJson?["sceneKey"]?.ToString();
                
                if (!string.IsNullOrEmpty(sceneKey))
                {
                    // If a specific scene key is requested, we'd need to navigate to it
                    // For now, log and continue with default behavior
                    Logger.Debug("[TalkReplyParser] Requested sceneKey='{0}' for character {1}", sceneKey, character.Name);
                }

                // Talk action is essentially a no-op when already in dialog
                // The dialog is already open, so we just continue
                ReplyParserLogger.LogSuccess("talk", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("talk", character, dialog, "Failed to execute talk action", ex);
            }
        }
    }
}

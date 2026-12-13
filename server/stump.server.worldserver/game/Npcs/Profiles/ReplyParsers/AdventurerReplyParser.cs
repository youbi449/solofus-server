using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "adventurer" action type - opens adventurer management
    /// ActionJson format: {"type":"adventurer"}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class AdventurerReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly RecruitAdventurerReplyParser RecruitParser = new RecruitAdventurerReplyParser();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "adventurer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "companion", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[AdventurerReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Backward compatibility:
                // "adventurer" used to close the dialog (interface not implemented).
                // We now map it to the recruitment flow so existing NPC dialogs keep working.
                Logger.Info("[AdventurerReplyParser] Redirecting 'adventurer' action to recruitAdventurer flow for character {0}", character.Id);
                RecruitParser.Execute(character, dialog, actionJson ?? new JObject());
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("adventurer", character, dialog, "Exception redirecting to recruitAdventurer flow", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

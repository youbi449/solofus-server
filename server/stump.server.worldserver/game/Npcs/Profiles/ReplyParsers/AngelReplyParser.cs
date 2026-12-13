using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "angel" action type - sets character alignment to Angel (Bonta)
    /// ActionJson format: {"type":"angel"}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T080)
    /// </summary>
    public sealed class AngelReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "angel", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[AngelReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Execute logic from legacy AngelReply
                character.ChangeAlignementSide(AlignmentSideEnum.ALIGNMENT_ANGEL);
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("angel", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("angel", character, dialog, "Exception during alignment change", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

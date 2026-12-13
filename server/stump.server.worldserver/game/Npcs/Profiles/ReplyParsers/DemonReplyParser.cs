using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "demon" action type - sets character alignment to Demon (Brakmar/Evil)
    /// ActionJson format: {"type":"demon"}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T081)
    /// </summary>
    public sealed class DemonReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "demon", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[DemonReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Execute logic from legacy DemonReply
                character.ChangeAlignementSide(AlignmentSideEnum.ALIGNMENT_EVIL);
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("demon", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("demon", character, dialog, "Exception during alignment change", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

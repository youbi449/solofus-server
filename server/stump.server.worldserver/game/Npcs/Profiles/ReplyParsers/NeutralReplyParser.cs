using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class NeutralReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "neutral", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[NeutralReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Execute logic from legacy NeutralReply
                character.ChangeAlignementSide(AlignmentSideEnum.ALIGNMENT_NEUTRAL);
                
                dialog.Close();
                ReplyParserLogger.LogSuccess("neutral", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("neutral", character, dialog, "Exception during alignment change", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

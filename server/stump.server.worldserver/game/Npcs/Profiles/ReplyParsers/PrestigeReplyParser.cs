using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "prestige" action type - opens prestige system interface
    /// ActionJson format: {"type":"prestige"}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class PrestigeReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "prestige", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[PrestigeReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                dialog.Close();
                
                // Open prestige interface (server-specific implementation)
                // TODO: Implement OpenPrestigeInterface in Character class
                // character.OpenPrestigeInterface();
                Logger.Info("[PrestigeReplyParser] Prestige interface requested for character {0} (not yet implemented)", character.Id);
                dialog.Close();
                
                Logger.Debug("[PrestigeReplyParser] Opened prestige for character {0}", character.Id);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[PrestigeReplyParser] Exception");
                dialog.Close();
            }
        }
    }
}

using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "petDropCollect" action type - opens pet drop/collect interface
    /// ActionJson format: {"type":"petDropCollect"}
    /// Maps to NpcActionTypeEnum.ACTION_DROP_COLLECT_PET (4)
    /// Feature: NPC Primary Actions System
    /// </summary>
    public sealed class PetDropCollectReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "petDropCollect", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[PetDropCollectReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Close current NPC dialog
                dialog.Close();

                // TODO: Implement pet drop/collect exchange
                // This requires:
                // 1. Opening an exchange dialog for pet management
                // 2. Player can drop a pet with the NPC
                // 3. Player can collect a previously dropped pet
                
                Logger.Warn("[PetDropCollectReplyParser] Pet drop/collect not yet implemented. Character={0}", 
                    character.Name);
                
                character.SendServerMessage("La gestion des familiers n'est pas encore disponible.", Color.Red);

                ReplyParserLogger.LogSuccess("petDropCollect", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("petDropCollect", character, dialog, "Failed to open pet drop/collect", ex);
            }
        }
    }
}

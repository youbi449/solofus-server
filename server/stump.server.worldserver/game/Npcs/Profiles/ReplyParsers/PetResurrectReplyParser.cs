using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "petResurrect" action type - opens pet resurrection interface
    /// ActionJson format: {"type":"petResurrect", "kamasCost":0}
    /// Maps to NpcActionTypeEnum.ACTION_RESURRECT_PET (7)
    /// Feature: NPC Primary Actions System
    /// </summary>
    public sealed class PetResurrectReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "petResurrect", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[PetResurrectReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Optional kamas cost parameter
                var kamasCost = 0;
                var costToken = actionJson?["kamasCost"];
                if (costToken != null && int.TryParse(costToken.ToString(), out var parsedCost))
                {
                    kamasCost = Math.Max(0, parsedCost);
                }

                // Close current NPC dialog
                dialog.Close();

                // TODO: Implement pet resurrection exchange
                // This requires:
                // 1. Opening an exchange dialog that shows dead pets
                // 2. Player selects a pet to resurrect
                // 3. Charge kamasCost if > 0
                // 4. Resurrect the pet
                
                Logger.Warn("[PetResurrectReplyParser] Pet resurrection not yet implemented. Character={0}, KamasCost={1}", 
                    character.Name, kamasCost);
                
                // Send a message to the player that this feature is not yet available
                character.SendServerMessage("La résurrection de familier n'est pas encore disponible.", Color.Red);

                ReplyParserLogger.LogSuccess("petResurrect", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("petResurrect", character, dialog, "Failed to open pet resurrection", ex);
            }
        }
    }
}

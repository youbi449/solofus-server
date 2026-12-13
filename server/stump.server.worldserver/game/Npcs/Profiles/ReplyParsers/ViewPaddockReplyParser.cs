using System;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "viewPaddock" action type - opens paddock listing interface
    /// ActionJson format: {"type":"viewPaddock", "areaId":1}
    /// Maps to NpcActionTypeEnum.ACTION_VIEW_PADDOCK (10)
    /// Feature: NPC Primary Actions System
    /// </summary>
    public sealed class ViewPaddockReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "viewPaddock", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[ViewPaddockReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            try
            {
                // Optional area filter
                int? areaId = null;
                var areaToken = actionJson?["areaId"];
                if (areaToken != null && int.TryParse(areaToken.ToString(), out var parsedAreaId) && parsedAreaId > 0)
                {
                    areaId = parsedAreaId;
                }

                // Close current NPC dialog
                dialog.Close();

                // TODO: Implement paddock listing
                // This requires:
                // 1. Query all paddocks in the area (or all if areaId is null)
                // 2. Send PaddockListMessage to client with paddock information
                // 3. Client displays paddock listing UI
                
                Logger.Warn("[ViewPaddockReplyParser] Paddock listing not yet implemented. Character={0}, AreaId={1}", 
                    character.Name, areaId?.ToString() ?? "all");
                
                character.SendServerMessage("La liste des enclos n'est pas encore disponible.", Color.Red);

                ReplyParserLogger.LogSuccess("viewPaddock", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("viewPaddock", character, dialog, "Failed to open paddock listing", ex);
            }
        }
    }
}

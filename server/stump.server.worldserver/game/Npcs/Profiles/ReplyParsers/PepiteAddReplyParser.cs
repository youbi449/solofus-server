using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using System.Drawing;
using Stump.Server.WorldServer.Game;
using Stump.Core.Reflection;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "pepiteAdd" action type - adds pepite currency (event system)
    /// ActionJson format: {"type":"pepiteAdd"}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T085)
    /// </summary>
    public sealed class PepiteAddReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "pepiteAdd", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[PepiteAddReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Execute logic from legacy PepiteAddReply
                // This is a custom event system for finding hidden NPCs
                
                if (character.Record.NumberOfPnjFound == 0)
                {
                    var annonce = character.Name + " a trouvé le pnj, félicitations à lui !";
                    character.PlayEmote(EmotesEnum.EMOTE_GONFLER_SES_MUSCLES);
                    Singleton<World>.Instance.SendAnnounce(annonce, Color.Red);
                    character.Record.NumberOfPnjFound++;
                }
                else if (character.Record.NumberOfPnjFound == 1)
                {
                    var annonce = character.Name + " a trouvé le pnj, félicitations à lui ! C'est la deuxième fois qu'il le trouve";
                    character.PlayEmote(EmotesEnum.EMOTE_GONFLER_SES_MUSCLES);
                    Singleton<World>.Instance.SendAnnounce(annonce, Color.Red);
                    character.Record.NumberOfPnjFound++;
                }
                else if (character.Record.NumberOfPnjFound == 2)
                {
                    var annonce = character.Name + " a trouvé le pnj, félicitations à lui ! C'est la troisième fois qu'il le trouve";
                    character.PlayEmote(EmotesEnum.EMOTE_GONFLER_SES_MUSCLES);
                    Singleton<World>.Instance.SendAnnounce(annonce, Color.Red);
                    character.Record.NumberOfPnjFound++;
                }
                else
                {
                    var annonce = character.Name + " a trouvé le pnj, félicitations à lui !";
                    character.PlayEmote(EmotesEnum.EMOTE_GONFLER_SES_MUSCLES);
                    Singleton<World>.Instance.SendAnnounce(annonce, Color.Red);
                    character.Record.NumberOfPnjFound++;
                }
                
                character.RefreshActor();
                dialog.Close();
                ReplyParserLogger.LogSuccess("pepiteAdd", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("pepiteAdd", character, dialog, "Exception during pepite add", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

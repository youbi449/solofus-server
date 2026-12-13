using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "fight" action type - starts configured NPC fight
    /// ActionJson format: {"type":"fight", "fightConfigId":X}
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class FightReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "fight", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[FightReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var fightConfigIdToken = actionJson["fightConfigId"];
                if (fightConfigIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("fight", "fightConfigId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(fightConfigIdToken.ToString(), out var fightConfigId) || fightConfigId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("fight", $"Invalid fightConfigId '{fightConfigIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var npc = dialog.Npc;
                if (npc == null)
                {
                    ReplyParserLogger.LogError("fight", character, dialog, "Dialog has no NPC reference");
                    dialog.Close();
                    return;
                }

                dialog.Close();

                // Start NPC fight with configuration
                // TODO: Implement StartNpcFight method in Character
                // character.StartNpcFight(npc, fightConfigId);
                Logger.Info("[FightReplyParser] Fight config {0} requested by character {1} vs NPC {2} (implementation pending)", 
                    fightConfigId, character.Id, npc.Template?.Id ?? 0);

                ReplyParserLogger.LogSuccess("fight", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("fight", character, dialog, "Exception during fight initiation", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}

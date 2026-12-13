using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class BountyAbandonDecisionReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "bounty:abandon:yes", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "bounty:abandon:no", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[BountyAbandonDecisionReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            var type = actionJson["type"]?.ToString();
            if (string.Equals(type, "bounty:abandon:no", StringComparison.OrdinalIgnoreCase))
            {
                dialog.Close();
                return;
            }

            var abandonedCount = BountyContractLifecycle.Instance
                .Abandon(character, BountyAbandonRequest.AllActive()).AffectedCount;
            if (abandonedCount > 0)
            {
                character.SendServerMessage($"Vos {abandonedCount} contrat(s) ont ete annules.", System.Drawing.Color.Orange);
            }
            else
            {
                character.SendServerMessage("Aucun contrat actif ou série de chasse à annuler.", System.Drawing.Color.Orange);
            }

            RefreshQuestList(character);
            BountyReputationService.SendCurrentZoneUiOverlay(character);
            dialog.Close();
        }

        private static void RefreshQuestList(Character character)
        {
            var client = character?.Client;
            if (client == null)
                return;

            ContextRoleplayHandler.HandleQuestListRequestMessage(client, new QuestListRequestMessage());
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    public sealed class BountyAbandonConfirmReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            var type = actionJson?["type"]?.ToString();
            return string.Equals(type, "bounty:abandon:confirm", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null)
            {
                Logger.Error("[BountyAbandonConfirmReplyParser] Null parameter(s): character={0}, dialog={1}",
                    character != null, dialog != null);
                return;
            }

            if (dialog.Npc?.Template == null)
            {
                Logger.Error("[BountyAbandonConfirmReplyParser] Missing NPC template for character {0}", character.Id);
                dialog.Close();
                return;
            }

            var packet = BountyBoardDialogBuilder.BuildAbandonConfirmDialog(dialog.Npc);
            if (!BountyDialogOverlaySender.TrySend(character, dialog, packet))
            {
                character.SendServerMessage("Impossible d'ouvrir la confirmation.", System.Drawing.Color.Red);
                dialog.Close();
            }
        }
    }

    internal static class BountyDialogOverlaySender
    {
        public static bool TrySendBoard(Character character, NpcDialog dialog, JObject actionJson = null,
            BountySlotRecord slot = null)
        {
            if (character == null || dialog == null)
                return false;

            var packet = TryResolveMode(actionJson, slot, out var mode)
                ? BountyBoardDialogBuilder.BuildDialogForMode(character, dialog.Npc, mode)
                : BountyBoardDialogBuilder.BuildDialog(character, dialog.Npc);

            return TrySend(character, dialog, packet);
        }

        public static bool TrySend(Character character, NpcDialog dialog, NpcDialogOverlayPacket packet)
        {
            if (character?.Client == null || dialog?.Npc?.Template == null || packet == null)
                return false;

            var scene = BuildScene(dialog.Npc.Template.Id, packet);
            if (scene == null)
                return false;

            if (!TrySetScene(dialog, scene))
                return false;

            SendOverlay(character, dialog.Npc, packet);
            return true;
        }

        private static bool TryResolveMode(JObject actionJson, BountySlotRecord slot, out BountyBoardMode mode)
        {
            if (slot?.BoardMode != null)
            {
                mode = slot.BoardMode.Value;
                return true;
            }

            var rawMode = actionJson?["mode"]?.ToString();
            if (!string.IsNullOrWhiteSpace(rawMode) &&
                Enum.TryParse(rawMode, true, out mode) &&
                Enum.IsDefined(typeof(BountyBoardMode), mode))
            {
                return true;
            }

            mode = BountyBoardMode.Mixed;
            return false;
        }

        private static NpcDialogScene BuildScene(int npcTemplateId, NpcDialogOverlayPacket packet)
        {
            var replies = BuildReplies(packet);
            var conditionsJson = BuildConditionsJson(packet);
            return new NpcDialogScene(
                id: packet.MessageSeqId,
                npcTemplateId: npcTemplateId,
                sceneKey: packet.SceneKey,
                messageLangId: packet.MessageI18nId,
                parameters: packet.Parameters != null ? packet.Parameters.ToList() : new List<string>(0),
                replies: replies,
                priorityOverride: null,
                defaultOrder: packet.PriorityApplied,
                questStage: packet.QuestState,
                conditionsJson: conditionsJson,
                isEnabled: true
            );
        }

        private static List<NpcDialogReply> BuildReplies(NpcDialogOverlayPacket packet)
        {
            var replies = new List<NpcDialogReply>();
            if (packet.Replies == null)
                return replies;

            byte order = 0;
            foreach (var overlayReply in packet.Replies)
            {
                var actionJson = overlayReply.ActionJson != null ? overlayReply.ActionJson.ToString() : "{}";
                var action = DialogReplyAction.FromJson(actionJson);
                replies.Add(new NpcDialogReply(
                    id: overlayReply.ReplyId,
                    runtimeId: overlayReply.ReplyId,
                    order: order++,
                    replyLangId: overlayReply.TextId,
                    action: action));
            }
            return replies;
        }

        private static string BuildConditionsJson(NpcDialogOverlayPacket packet)
        {
            if (packet.MatchedConditions == null || packet.MatchedConditions.Count == 0)
                return null;

            var jConditions = new JArray();
            foreach (var condition in packet.MatchedConditions)
            {
                var obj = new JObject { ["type"] = condition.Type };
                if (condition.Value != null)
                    obj["value"] = condition.Value.DeepClone();
                jConditions.Add(obj);
            }

            return jConditions.ToString();
        }

        private static bool TrySetScene(NpcDialog dialog, NpcDialogScene scene)
        {
            var field = typeof(NpcDialog).GetField("_currentOverlayScene", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null)
                return false;

            field.SetValue(dialog, scene);
            return true;
        }

        private static void SendOverlay(Character character, Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs.Npc npc,
            NpcDialogOverlayPacket packet)
        {
            BountyReputationService.SendCurrentZoneUiOverlay(character);
            ClientOverlayService.Instance.SendNpcDialogOverlay(character.Client, packet);

            var replyBuffer = packet.Replies != null
                ? packet.Replies.Select(r => (uint)r.ReplyId).ToArray()
                : new uint[0];

            var parameterBuffer = packet.Parameters != null ? packet.Parameters.ToArray() : new string[0];

            var messageIdToSend = (uint)packet.MessageI18nId;
            character.Client.Send(new NpcDialogQuestionMessage(messageIdToSend, parameterBuffer, replyBuffer));
            character.Client.IgnoreNextNpcDialogLeaveRequest(TimeSpan.FromMilliseconds(750));
        }
    }
}

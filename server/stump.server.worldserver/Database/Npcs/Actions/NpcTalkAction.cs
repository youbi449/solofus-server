using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Newtonsoft.Json.Linq;

namespace Stump.Server.WorldServer.Database.Npcs.Actions
{
    [Discriminator("Talk", typeof(NpcActionDatabase), typeof(NpcActionRecord))]
    public class NpcTalkAction : NpcActionDatabase
    {
        public override NpcActionTypeEnum[] ActionType
        {
            get
            {
                return new [] { NpcActionTypeEnum.ACTION_TALK };
            }
        }

        public NpcTalkAction(NpcActionRecord record)
            : base(record)
        {
        }

        /// <summary>
        /// Parameter 0 - DEPRECATED: Legacy MessageId no longer used (overlay system active)
        /// Kept for database compatibility only
        /// </summary>
        public int MessageId
        {
            get { return Record.GetParameter<int>(0); }
            set { Record.SetParameter(0, value); }
        }

        public override void Execute(Npc npc, Character character)
        {
            System.Console.WriteLine($"[DEBUG] NpcTalkAction.Execute() - NPC: {npc.Id} (Template: {npc.TemplateId}), Character: {character.Name}");

            var dialog = new NpcDialog(character, npc);
            dialog.Open();

            // Feature: 001-npc-overlay-migration - Use ONLY overlay system
            var profile = Game.Npcs.Profiles.NpcProfileCache.Instance.Get(npc.TemplateId);
            if (profile == null && !Game.Bounties.BountyBoardDialogBuilder.IsBountyBoard(npc))
            {
                System.Console.WriteLine($"[ERROR] No overlay profile found for NPC template {npc.TemplateId}");
                dialog.Close();
                return;
            }

            // Resolve scene via overlay composer (priority: quest scenes > greeting > default)
            var overlayPacket = Game.Npcs.Profiles.NpcOverlayService.Composer.Compose(character, npc);
            if (overlayPacket == null)
            {
                System.Console.WriteLine($"[ERROR] Failed to compose overlay packet for NPC {npc.TemplateId}");
                dialog.Close();
                return;
            }

            System.Console.WriteLine($"[DEBUG] Using overlay system for NPC {npc.Id} (Template: {npc.TemplateId})");
            
            // Build replies list from overlay packet so Reply() can resolve actions
            var overlayReplies = new List<NpcDialogReply>();
            if (overlayPacket.Replies != null)
            {
                byte order = 0;
                foreach (var overlayReply in overlayPacket.Replies)
                {
                    var actionJson = overlayReply.ActionJson != null
                        ? overlayReply.ActionJson.ToString()
                        : "{}";
                    var action = DialogReplyAction.FromJson(actionJson);
                    overlayReplies.Add(new NpcDialogReply(
                        id: overlayReply.ReplyId,
                        runtimeId: overlayReply.ReplyId,
                        order: order++,
                        replyLangId: overlayReply.TextId,
                        action: action));
                }
            }

            string conditionsJson = null;
            if (overlayPacket.MatchedConditions != null && overlayPacket.MatchedConditions.Count > 0)
            {
                var jConditions = new JArray();
                foreach (var condition in overlayPacket.MatchedConditions)
                {
                    var obj = new JObject
                    {
                        ["type"] = condition.Type
                    };
                    if (condition.Value != null)
                    {
                        obj["value"] = condition.Value.DeepClone();
                    }
                    jConditions.Add(obj);
                }
                conditionsJson = jConditions.ToString();
            }

            // CRITICAL: Store scene in NpcDialog BEFORE sending to client
            // This enables Reply() method to execute overlay ActionJson when client responds
            var scene = new NpcDialogScene(
                id: overlayPacket.MessageSeqId,
                npcTemplateId: npc.TemplateId,
                sceneKey: overlayPacket.SceneKey,
                messageLangId: overlayPacket.MessageI18nId,
                parameters: overlayPacket.Parameters != null ? overlayPacket.Parameters.ToList() : new List<string>(0),
                replies: overlayReplies,
                priorityOverride: null,
                defaultOrder: overlayPacket.PriorityApplied,
                questStage: overlayPacket.QuestState,
                conditionsJson: conditionsJson,
                isEnabled: true
            );
            
            // Use reflection to set _currentOverlayScene (ChangeScene expects scene key, not object)
            var field = typeof(Game.Dialogs.Npcs.NpcDialog).GetField("_currentOverlayScene", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(dialog, scene);
                System.Console.WriteLine($"[DEBUG] Stored overlay scene via reflection: {scene.SceneKey}, replies={scene.Replies.Count}");
            }
            else
            {
                System.Console.WriteLine($"[ERROR] Could not access _currentOverlayScene field via reflection!");
            }
            
            // Send overlay to client
            Services.ClientOverlayService.Instance.SendNpcDialogOverlay(character.Client, overlayPacket);

            // Extract reply IDs and parameters from overlay
            var replyBuffer = overlayPacket.Replies != null
                ? System.Linq.Enumerable.Select(overlayPacket.Replies, r => (uint)r.ReplyId).ToArray()
                : new uint[0];

            var parameterBuffer = overlayPacket.Parameters != null
                ? overlayPacket.Parameters.ToArray()
                : new string[0];

            // Send the question from the already-composed packet. Calling the
            // roleplay helper here would compose and send the same overlay twice.
            character.Client.Send(new NpcDialogQuestionMessage(
                (uint)overlayPacket.MessageI18nId,
                parameterBuffer,
                replyBuffer));

            System.Console.WriteLine($"[DEBUG] Overlay talk action completed: messageId={overlayPacket.MessageI18nId}, replies={replyBuffer.Length}");
        }
    }
}

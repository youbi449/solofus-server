using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Replies;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.Server.WorldServer.Handlers.Dialogs;
using Stump.Server.WorldServer.Services;
using NLog;

namespace Stump.Server.WorldServer.Game.Dialogs.Npcs
{
    public class NpcDialog : IDialog
    {
        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();

        public NpcDialog(Character character, Npc npc)
        {
            Character = character;
            Npc = npc;
        }

        private Game.Npcs.Profiles.NpcDialogScene _currentOverlayScene = null;

        // Expose current overlay scene key for action parsers (e.g., EndReplyParser)
        public string CurrentOverlaySceneKey => _currentOverlayScene?.SceneKey;

        public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_DIALOG;

        public Character Character
        {
            get;
        }

        public Npc Npc
        {
            get;
        }

        public virtual void Open()
        {
            System.Console.WriteLine($"[DEBUG] NpcDialog.Open() called - Character: {Character.Name}, NPC: {Npc.Id}");
            Character.SetDialog(this);
            System.Console.WriteLine($"[DEBUG] Sending NpcDialogCreationMessage to client");
            ContextRoleplayHandler.SendNpcDialogCreationMessage(Character.Client, Npc);
            System.Console.WriteLine($"[DEBUG] NpcDialogCreationMessage sent");
        }

        public virtual void Close()
        {
            DialogHandler.SendLeaveDialogMessage(Character.Client, DialogType);
            Character.CloseDialog(this);
        }

        public virtual void Reply(int replyId)
        {
            // Use ONLY overlay system (legacy system removed)
            if (_currentOverlayScene == null)
            {
                logger.Warn($"[NpcDialog] No overlay scene loaded, cannot process reply {replyId}");
                Close();
                return;
            }

            var overlayReply = _currentOverlayScene.Replies?.FirstOrDefault(r => r.RuntimeId == replyId);
            if (overlayReply == null)
            {
                logger.Warn($"[NpcDialog] Reply {replyId} not found in current overlay scene");
                Close();
                return;
            }

            logger.Debug($"[NpcDialog] Found overlay reply: RuntimeId={replyId}, ReplyLangId={overlayReply.ReplyLangId}");

            // Check if reply has an action
            if (overlayReply.Action == null)
            {
                logger.Warn($"[NpcDialog] Overlay reply {replyId} has no Action - closing dialog");
                Close();
                return;
            }

            // Get ActionJson from DialogReplyAction.Raw
            var actionJson = overlayReply.Action.Raw?.ToString();
            if (string.IsNullOrWhiteSpace(actionJson))
            {
                logger.Warn($"[NpcDialog] Overlay reply {replyId} has no ActionJson - closing dialog");
                Close();
                return;
            }

            logger.Debug($"[NpcDialog] ActionJson: {actionJson}");

            // Build logging context
            var context = new Game.Npcs.Profiles.DialogReplyAction.LogContext
            {
                NpcTemplateId = Npc?.Template?.Id ?? 0,
                SceneKey = _currentOverlayScene.SceneKey,
                ReplyId = replyId,
                CharacterId = Character.Id,
                CharacterName = Character.Name
            };

            // Execute action via DialogReplyAction (handles logging, errors, fallback)
            logger.Info($"[NpcDialog] Executing overlay action: {overlayReply.Action.Type} (replyId={replyId})");
            bool success = Game.Npcs.Profiles.DialogReplyAction.Execute(Character, this, actionJson, context);

            if (success)
            {
                logger.Info($"[NpcDialog] ✅ Overlay action executed successfully: {overlayReply.Action.Type}");
            }
            else
            {
                logger.Warn($"[NpcDialog] ⚠️ Overlay action failed (fallback executed): {overlayReply.Action.Type}");
            }
        }

        /// <summary>
        /// Changes dialog to a new scene using overlay-based system
        /// Resolves scene from NPC profile, composes overlay packet, and sends to client
        /// Feature: 001-npc-overlay-migration (Phase 5 - T033)
        /// </summary>
        /// <param name="sceneKey">Scene key to load (e.g., "greeting", "quest:1234:start", custom scene name)</param>
        public void ChangeScene(string sceneKey)
        {
            if (Npc == null || Character == null)
            {
                System.Console.WriteLine($"[ERROR] ChangeScene() called with null Npc or Character");
                Close();
                return;
            }

            // Compose overlay packet using composer to ensure enriched metadata
            // If sceneKey is null, it resolves the best scene based on quest progress
            var overlayPacket = Game.Npcs.Profiles.NpcOverlayService.Composer.Compose(Character, Npc, sceneKey);
            if (overlayPacket == null)
            {
                System.Console.WriteLine($"[ERROR] Failed to compose overlay packet for scene '{sceneKey ?? "auto"}' on NPC {Npc.Id}");
                Close();
                return;
            }

            // Extract the resolved scene to store it (needed for reply processing)
            var profile = Game.Npcs.Profiles.NpcProfileCache.Instance.Get(Npc.Template.Id);
            if (profile != null && profile.TryGetScene(overlayPacket.SceneKey, out var scene))
            {
                _currentOverlayScene = scene;
            }
            else
            {
                logger.Warn($"[NpcDialog] Scene '{overlayPacket.SceneKey}' resolved by composer but not found in profile! Closing dialog.");
                Close();
                return;
            }

            // Send overlay to client
            var client = Character.Client;
            if (client != null)
            {
                ClientOverlayService.Instance.SendNpcDialogOverlay(client, overlayPacket);

                // Extract reply IDs and parameters from overlay
                var replyBuffer = overlayPacket.Replies != null
                    ? overlayPacket.Replies.Select(r => (uint)r.ReplyId).ToArray()
                    : new uint[0];

                var parameterBuffer = overlayPacket.Parameters != null
                    ? overlayPacket.Parameters.ToArray()
                    : new string[0];

                // IMPORTANT:
                // Do not call SendNpcDialogQuestionMessage here because that method recomposes
                // a fresh overlay from default context and can overwrite the explicit scene transition.
                // We must send the question payload from the already resolved overlayPacket.
                var messageIdToSend = (uint)overlayPacket.MessageI18nId;
                client.Send(new NpcDialogQuestionMessage(messageIdToSend, parameterBuffer, replyBuffer));

                System.Console.WriteLine($"[DEBUG] ChangeScene() successful: scene='{sceneKey}', messageId={overlayPacket.MessageI18nId}, replies={replyBuffer.Length}");
            }
            else
            {
                System.Console.WriteLine($"[WARN] Character {Character.Id} has no client, cannot send scene update");
                Close();
            }
        }
    }
}

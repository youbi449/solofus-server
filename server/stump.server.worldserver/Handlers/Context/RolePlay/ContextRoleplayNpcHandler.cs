using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Exchanges.BidHouse;
using NLog;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Handlers.Context.RolePlay
{
    public partial class ContextRoleplayHandler : WorldHandlerContainer
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        [WorldHandler(NpcGenericActionRequestMessage.Id)]
        public static void HandleNpcGenericActionRequestMessage(WorldClient client, NpcGenericActionRequestMessage message)
        {
            if (client.Character?.Map == null)
                return;

            var existingBidHouse = client.Character.Dialog as BidHouseExchange;
            if (existingBidHouse != null && existingBidHouse.Npc == null)
            {
                var bidbuy = new BidHouseExchange(client.Character, existingBidHouse.Types,
                    existingBidHouse.MaxItemLevel, !existingBidHouse.Buy);
                bidbuy.Open();
            }
            else
            {
                // Log the contextualId (actor id) of the clicked NPC coming from the client
                logger.Debug("[ContextRoleplayNpcHandler] Clicked NPC contextualId={0} (from client)", message.NpcId);

                var npc = client.Character.Map.GetActor<RolePlayActor>(message.NpcId) as IInteractNpc;

                if (npc == null)
                {
                    logger.Warn("[ContextRoleplayNpcHandler] No IInteractNpc found on map for contextualId={0} (Character={1})", message.NpcId, client.Character?.Name);
                    return;
                }

                // Feature: NPC Primary Actions System (Phase 11)
                // Action type is now handled by Npc.InteractWith via PrimaryActionsJson in the profile
                // No more hack needed - the Npc class routes actions correctly based on the profile
                var actionType = (NpcActionTypeEnum)message.NpcActionId;
                
                npc.InteractWith(actionType, client.Character);
            }
        }

        [WorldHandler(NpcDialogReplyMessage.Id)]
        public static void HandleNpcDialogReplyMessage(WorldClient client, NpcDialogReplyMessage message)
        {
            client.Character.ReplyToNpc((int)message.ReplyId);
        }

        public static void SendNpcDialogCreationMessage(IPacketReceiver client, Npc npc)
        {
            // Pré-vérifications côté serveur pour s'assurer que le client pourra ouvrir l'UI
            try
            {
                var worldClient = client as WorldClient;
                var character = worldClient?.Character;

                if (npc == null)
                {
                    logger.Error("[ContextRoleplayNpcHandler] Npc is null in SendNpcDialogCreationMessage");
                }
                if (character == null)
                {
                    logger.Warn("[ContextRoleplayNpcHandler] Unable to resolve Character from IPacketReceiver when sending NpcDialogCreationMessage");
                }

                if (npc != null && character != null)
                {
                    // 1) Vérifier la map
                    if (character.Map == null || npc.Position?.Map == null)
                    {
                        logger.Warn("[ContextRoleplayNpcHandler] Map is null (character.Map or npc.Position.Map) for Character={0}, NpcId={1}", character.Name, npc?.Id);
                    }
                    else if (character.Map != npc.Position.Map)
                    {
                        logger.Warn("[ContextRoleplayNpcHandler] Character and NPC are not on the same map. CharacterMap={0}, NpcMap={1}, NpcId={2}", character.Map.Id, npc.Position.Map.Id, npc.Id);
                    }

                    // 2) Vérifier que l'acteur existe bien côté serveur (même contextualId)
                    var actor = character.Map?.GetActor<RolePlayActor>(npc.Id);
                    if (actor == null)
                    {
                        logger.Warn("[ContextRoleplayNpcHandler] No actor found on map with contextualId={0} when preparing NpcDialogCreationMessage (Character={1})", npc.Id, character.Name);
                    }
                    else
                    {
                        // 3) Vérifier le type
                        if (!(actor is Npc))
                        {
                            logger.Warn("[ContextRoleplayNpcHandler] Actor with contextualId={0} is not a Npc (actual type: {1})", npc.Id, actor.GetType().Name);
                        }

                        // 4) Vérifier la visibilité et les infos envoyées dans MapComplementaryInformations
                        try
                        {
                            bool canSee = actor.CanBeSee(character);
                            var infos = actor.GetGameContextActorInformations(character) as Stump.DofusProtocol.Types.GameRolePlayNpcInformations;
                            logger.Debug("[ContextRoleplayNpcHandler] Pre-checks for NpcDialogCreation: canSee={0}, hasNpcInfos={1}, npcId(contextual)={2}, templateId={3}", canSee, infos != null, npc.Id, (actor as Npc)?.TemplateId);
                            if (!canSee)
                            {
                                logger.Warn("[ContextRoleplayNpcHandler] Character cannot see NPC contextualId={0} at this moment (UI may not open)", npc.Id);
                            }
                            if (infos == null)
                            {
                                logger.Warn("[ContextRoleplayNpcHandler] Actor informations for contextualId={0} are not GameRolePlayNpcInformations (UI may not open)", npc.Id);
                            }
                        }
                        catch (System.Exception ex)
                        {
                            logger.Error(ex, "[ContextRoleplayNpcHandler] Exception while validating actor infos for contextualId={0}", npc.Id);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                logger.Error(ex, "[ContextRoleplayNpcHandler] Exception in pre-checks before sending NpcDialogCreationMessage");
            }

            // Log the npcId that will be sent in NpcDialogCreationMessage (this is the contextualId expected by the client)
            logger.Debug("[ContextRoleplayNpcHandler] Sending NpcDialogCreationMessage: npcId={0} (contextualId), mapId={1}", npc.Id, npc.Position.Map.Id);
            client.Send(new NpcDialogCreationMessage(npc.Position.Map.Id, npc.Id));
        }

        public static void SendNpcDialogQuestionMessage(IPacketReceiver client, Npc npc, NpcMessage message, IEnumerable<uint> replies, params string[] parameters)
        {
            var worldClient = client as WorldClient;

            // CRITICAL: Always use NpcDialogOverlayComposer (no legacy fallback)
            // Per Principle X: "ALWAYS use overlays for quest/NPC/i18n updates"
            if (worldClient == null || npc == null || worldClient.Character == null)
            {
                logger.Error("[ContextRoleplayNpcHandler] Cannot send NPC dialog: Invalid client or NPC context");
                return;
            }

            var overlayPacket = Game.Npcs.Profiles.NpcOverlayService.Composer.Compose(worldClient.Character, npc);
            if (overlayPacket == null)
            {
                // Fallback: allow legacy dialogs when an overlay profile isn't available.
                // This is critical for custom NPCs created via CRUD that haven't been published as overlay profiles yet.
                var npcTemplateId = npc.Template?.Id ?? 0;
                logger.Warn("[ContextRoleplayNpcHandler] No NPC overlay profile found for NPC {0} (Template: {1}). Falling back to legacy NpcDialogQuestionMessage.",
                    npc.Id, npcTemplateId);

                if (message == null || message.MessageId == 0)
                {
                    logger.Error("[ContextRoleplayNpcHandler] Cannot fallback NPC dialog: missing message for NPC {0} (Template: {1})", npc.Id, npcTemplateId);
                    return;
                }

                // Ensure the client receives the actual text for the messageId from DB (langs)
                ClientOverlayService.Instance.SendI18nPairs(worldClient, new List<uint> { message.MessageId });

                // Ensure reply texts are covered by pushing replyId -> textId alias pairs (and the corresponding i18n texts)
                var replyBufferFallback = (replies ?? Enumerable.Empty<uint>())
                    .Where(r => r > 0)
                    .Distinct()
                    .ToArray();

                if (replyBufferFallback.Length > 0)
                {
                    EnsureReplyTextCoverage(worldClient, npcTemplateId, replyBufferFallback, new Dictionary<uint, uint>(), message.Id);
                }

                var parameterBufferFallback = (parameters != null && parameters.Length > 0)
                    ? parameters
                    : (message.Parameters != null ? message.Parameters.ToArray() : new string[0]);

                client.Send(new NpcDialogQuestionMessage(message.MessageId, parameterBufferFallback, replyBufferFallback));
                return;
            }

            // Send overlay data to client (i18n pairs, reply texts)
            ClientOverlayService.Instance.SendNpcDialogOverlay(worldClient, overlayPacket);

            // Extract reply IDs from overlay (Replies are OverlayReply objects)
            var replyBuffer = (overlayPacket.Replies ?? new List<NpcDialogOverlayPacket.OverlayReply>())
                .Select(r => (uint)r.ReplyId)
                .Distinct()
                .ToArray();

            // Extract message parameters from overlay
            var parameterBuffer = (overlayPacket.Parameters ?? new List<string>()).ToArray();

            // Use overlay message ID (i18n/d2o ID, NOT DB primary key)
            var messageIdToSend = (uint)overlayPacket.MessageI18nId;

            // Build reply alias map for fallback text coverage
            var knownAliasMap = new Dictionary<uint, uint>();
            if (overlayPacket.ReplyAliasMap != null)
            {
                foreach (var kvp in overlayPacket.ReplyAliasMap)
                {
                    if (!knownAliasMap.ContainsKey(kvp.Key))
                    {
                        knownAliasMap[kvp.Key] = kvp.Value;
                    }
                }
            }

            // Ensure all reply texts covered (fetch missing from DB if needed)
            if (replyBuffer.Length > 0)
            {
                EnsureReplyTextCoverage(worldClient, npc.Template?.Id ?? 0, replyBuffer, knownAliasMap, message?.Id);
            }

            // Send dialog question message to client
            client.Send(new NpcDialogQuestionMessage(messageIdToSend, parameterBuffer, replyBuffer));
        }

        private static void EnsureReplyTextCoverage(WorldClient client, int npcTemplateId, uint[] replyIds, Dictionary<uint, uint> knownAliasMap, int? messageId)
        {
            if (client == null || replyIds == null || replyIds.Length == 0)
                return;

            var missing = replyIds
                .Where(id => id > 0 && (knownAliasMap == null || !knownAliasMap.ContainsKey(id)))
                .Distinct()
                .ToArray();

            if (missing.Length == 0)
                return;

            var fallbackPairs = FetchOverlayReplyPairs(npcTemplateId, missing, messageId);
            if (fallbackPairs.Count == 0)
            {
                logger.Warn("[ContextRoleplayNpcHandler] Missing alias pairs for replies [{0}] on npc {1} after primary dispatch", string.Join(",", missing), npcTemplateId);
                return;
            }

            var textIds = fallbackPairs.Select(p => p.Value).Distinct().ToList();
            if (textIds.Count > 0)
            {
                ClientOverlayService.Instance.SendI18nPairs(client, textIds);
            }

            ClientOverlayService.Instance.SendI18nPairs(client, fallbackPairs, "NpcDialogRepliesFallback");

            foreach (var pair in fallbackPairs)
            {
                if (!knownAliasMap.ContainsKey(pair.Key))
                {
                    knownAliasMap[pair.Key] = pair.Value;
                }
            }
        }

        private static List<KeyValuePair<uint, uint>> FetchOverlayReplyPairs(int npcTemplateId, uint[] replyIds, int? messageId)
        {
            var resolveMap = new Dictionary<uint, uint>();
            if (npcTemplateId <= 0 || replyIds == null || replyIds.Length == 0)
                return new List<KeyValuePair<uint, uint>>(0);

            try
            {
                var db = Stump.Server.WorldServer.WorldServer.Instance.DBAccessor.Database;
                var placeholders = string.Join(",", replyIds.Select((_, index) => "@" + index));
                var npcPlaceholder = "@" + replyIds.Length;
                var sql = $"SELECT dr.ReplyRuntimeId, dr.ReplyLangId FROM dialog_replies dr INNER JOIN dialog_scenes ds ON ds.Id = dr.SceneId WHERE ds.NpcTemplateId = {npcPlaceholder} AND dr.ReplyRuntimeId IN ({placeholders})";
                var parameters = replyIds.Cast<object>().ToList();
                parameters.Add(npcTemplateId);
                var rows = db.Query<(int ReplyRuntimeId, int ReplyLangId)>(sql, parameters.ToArray());
                foreach (var row in rows)
                {
                    uint replyId = (uint)row.ReplyRuntimeId;
                    uint textId = (uint)row.ReplyLangId;
                    if (textId > 0 && !resolveMap.ContainsKey(replyId))
                    {
                        resolveMap[replyId] = textId;
                    }
                }
            }
            catch (System.Exception ex)
            {
                logger.Error(ex, "[ContextRoleplayNpcHandler] Failed to fetch overlay reply pairs for npc {0}", npcTemplateId);
            }

            foreach (var replyId in replyIds)
            {
                if (replyId == 0 || resolveMap.ContainsKey(replyId))
                    continue;

                try
                {
                    var db = Stump.Server.WorldServer.WorldServer.Instance.DBAccessor.Database;
                    int textId = 0;

                    if (messageId.HasValue && messageId.Value > 0)
                    {
                        textId = db.Query<int>(
                                "SELECT ReplyTextId FROM npcs_replies WHERE ReplyId = @0 AND MessageId = @1 AND ReplyTextId IS NOT NULL AND ReplyTextId > 0 ORDER BY Id DESC LIMIT 1",
                                (int)replyId,
                                messageId.Value)
                            .FirstOrDefault();
                    }

                    if (textId <= 0)
                    {
                        textId = db.Query<int>(
                                "SELECT ReplyTextId FROM npcs_replies WHERE ReplyId = @0 AND ReplyTextId IS NOT NULL AND ReplyTextId > 0 ORDER BY Id DESC LIMIT 1",
                                (int)replyId)
                            .FirstOrDefault();
                    }

                    if (textId > 0 && !resolveMap.ContainsKey(replyId))
                    {
                        resolveMap[replyId] = (uint)textId;
                    }
                }
                catch (System.Exception ex)
                {
                    logger.Warn(ex, "[ContextRoleplayNpcHandler] Failed to fetch legacy reply pair for reply {0} (npc {1})", replyId, npcTemplateId);
                }
            }

            return replyIds
                .Where(id => id > 0 && resolveMap.ContainsKey(id))
                .Select(id => new KeyValuePair<uint, uint>(id, resolveMap[id]))
                .ToList();
        }
    }
}

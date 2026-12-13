using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Npcs.Profiles;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcDialogProfile
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly Dictionary<string, NpcDialogScene> m_scenesByKey;
        private List<NpcPrimaryAction> m_primaryActions;

        public NpcDialogProfile(
            NpcProfileRecord profile,
            IEnumerable<DialogSceneRecord> scenes,
            IEnumerable<DialogReplyRecord> replies,
            OverlayPublicationLogRecord latestPublication)
        {
            Profile = profile;
            LoadedAtUtc = DateTime.UtcNow;
            UpdatedAt = profile?.UpdatedAt ?? DateTime.MinValue;
            PublicationMetadata = latestPublication != null
                ? new NpcOverlayPublicationMetadata(
                    latestPublication.ProfileId,
                    latestPublication.PublishedVersion,
                    latestPublication.PublishedAt)
                : null;

            var repliesByScene = replies
                .GroupBy(r => r.SceneId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(BuildReply).ToList());

            m_scenesByKey = new Dictionary<string, NpcDialogScene>();
            foreach (var sceneRecord in scenes)
            {
                var sceneReplies = repliesByScene.TryGetValue(sceneRecord.Id, out var list)
                    ? list
                    : new List<NpcDialogReply>(0);

                var scene = new NpcDialogScene(
                    sceneRecord.Id,
                    sceneRecord.NpcTemplateId,
                    sceneRecord.SceneKey,
                    sceneRecord.MessageLangId,
                    NpcDialogScene.ParseParameters(sceneRecord.ParametersJson),
                    sceneReplies,
                    sceneRecord.PriorityOverride,
                    sceneRecord.DefaultOrder,
                    sceneRecord.QuestStage,
                    sceneRecord.ConditionsJson,
                    sceneRecord.IsEnabled);

                m_scenesByKey[scene.SceneKey] = scene;
            }
        }

        public NpcProfileRecord Profile { get; }

        public DateTime UpdatedAt { get; }

        public DateTime LoadedAtUtc { get; }

        public IReadOnlyCollection<NpcDialogScene> Scenes => m_scenesByKey.Values;

        public NpcOverlayPublicationMetadata PublicationMetadata { get; }

        public bool TryGetScene(string sceneKey, out NpcDialogScene scene)
        {
            if (string.IsNullOrWhiteSpace(sceneKey))
            {
                scene = null;
                return false;
            }

            return m_scenesByKey.TryGetValue(sceneKey, out scene);
        }

        public NpcDialogScene GetDefaultScene()
        {
            var enabledScenes = m_scenesByKey.Values
                .Where(s => s != null && s.IsEnabled)
                .ToList();

            if (enabledScenes.Count == 0)
                return null;

            // A banker must always start from its dedicated bank scene. Old
            // imported "greeting" scenes contain informational replies and
            // would otherwise hide the only reply that opens the bank.
            if (string.Equals(Profile?.Kind, "banker", StringComparison.OrdinalIgnoreCase)
                && m_scenesByKey.TryGetValue("bank:default", out var bankScene)
                && bankScene != null
                && bankScene.IsEnabled)
            {
                return bankScene;
            }

            var defaultStageScene = enabledScenes
                .Where(s => s.Stage == NpcDialogScene.OverlayQuestStage.Default)
                .OrderByDescending(s => s.PriorityApplied)
                .ThenBy(s => s.SceneKey, StringComparer.Ordinal)
                .FirstOrDefault();
            if (defaultStageScene != null)
                return defaultStageScene;

            if (m_scenesByKey.TryGetValue("greeting", out var greeting) && greeting != null && greeting.IsEnabled)
            {
                return greeting;
            }

            return null;
        }

        public sealed class NpcOverlayPublicationMetadata
        {
            public NpcOverlayPublicationMetadata(int profileId, string publishedVersion, DateTime publishedAt)
            {
                ProfileId = profileId;
                PublishedVersion = publishedVersion;
                PublishedAt = publishedAt;
            }

            public int ProfileId { get; }

            public string PublishedVersion { get; }

            public DateTime PublishedAt { get; }
        }

        private static NpcDialogReply BuildReply(DialogReplyRecord record)
        {
            var action = DialogReplyAction.FromJson(record.ActionJson);
            return new NpcDialogReply(
                record.Id,
                record.ReplyRuntimeId,
                record.ReplyOrder,
                record.ReplyLangId,
                action);
        }

        #region Primary Actions System (Phase 11)

        /// <summary>
        /// Represents a primary NPC action (from PrimaryActionsJson)
        /// </summary>
        public sealed class NpcPrimaryAction
        {
            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("priority")]
            public int Priority { get; set; }

            [JsonProperty("label")]
            public string Label { get; set; }

            /// <summary>
            /// Maps action type string to NpcActionTypeEnum
            /// </summary>
            public NpcActionTypeEnum GetActionTypeEnum()
            {
                if (string.IsNullOrEmpty(Type))
                    return NpcActionTypeEnum.ACTION_TALK;

                switch (Type.ToLowerInvariant())
                {
                    case "talk":
                        return NpcActionTypeEnum.ACTION_TALK;
                    case "shop":
                        return NpcActionTypeEnum.ACTION_BUY_SELL;
                    case "exchange":
                        return NpcActionTypeEnum.ACTION_EXCHANGE;
                    case "petdropcollect":
                        return NpcActionTypeEnum.ACTION_DROP_COLLECT_PET;
                    case "petresurrect":
                        return NpcActionTypeEnum.ACTION_RESURRECT_PET;
                    case "mounttrade":
                        return NpcActionTypeEnum.ACTION_TRADE_MOUNT;
                    case "viewhouses":
                        return NpcActionTypeEnum.ACTION_VIEW_HOUSES;
                    case "viewpaddock":
                        return NpcActionTypeEnum.ACTION_VIEW_PADDOCK;
                    default:
                        Logger.Warn("[NpcDialogProfile] Unknown primary action type: {0}, defaulting to TALK", Type);
                        return NpcActionTypeEnum.ACTION_TALK;
                }
            }
        }

        /// <summary>
        /// Gets the list of primary actions for this NPC, ordered by priority (highest first)
        /// </summary>
        public IReadOnlyList<NpcPrimaryAction> GetPrimaryActions()
        {
            if (m_primaryActions != null)
                return m_primaryActions;

            m_primaryActions = new List<NpcPrimaryAction>();

            if (Profile == null || string.IsNullOrWhiteSpace(Profile.PrimaryActionsJson))
            {
                // Default to talk if no actions defined
                m_primaryActions.Add(new NpcPrimaryAction { Type = "talk", Priority = 100 });
                return m_primaryActions;
            }

            try
            {
                var actions = JsonConvert.DeserializeObject<List<NpcPrimaryAction>>(Profile.PrimaryActionsJson);
                if (actions != null && actions.Count > 0)
                {
                    m_primaryActions = actions.OrderByDescending(a => a.Priority).ToList();
                }
                else
                {
                    m_primaryActions.Add(new NpcPrimaryAction { Type = "talk", Priority = 100 });
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[NpcDialogProfile] Failed to parse PrimaryActionsJson for template {0}: {1}", 
                    Profile?.TemplateId ?? 0, Profile?.PrimaryActionsJson);
                m_primaryActions.Add(new NpcPrimaryAction { Type = "talk", Priority = 100 });
            }

            return m_primaryActions;
        }

        /// <summary>
        /// Checks if this NPC supports a specific action type
        /// </summary>
        public bool SupportsAction(NpcActionTypeEnum actionType)
        {
            return GetPrimaryActions().Any(a => a.GetActionTypeEnum() == actionType);
        }

        /// <summary>
        /// Gets the highest priority action type for this NPC
        /// </summary>
        public NpcActionTypeEnum GetDefaultActionType()
        {
            var actions = GetPrimaryActions();
            if (actions.Count == 0)
                return NpcActionTypeEnum.ACTION_TALK;

            return actions[0].GetActionTypeEnum();
        }

        #endregion
    }
}

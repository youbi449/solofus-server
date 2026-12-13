using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Database.I18n;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcDialogOverlayPacket
    {
        private NpcDialogOverlayPacket(
            int npcTemplateId,
            string npcKind,
            string sceneKey,
            string questState,
            int priorityApplied,
            int messageSeqId,
            int messageI18nId,
            string resolvedText,
            IReadOnlyList<string> parameters,
            IReadOnlyList<OverlayReply> replies,
            IReadOnlyList<NpcDialogScene.NpcDialogCondition> matchedConditions,
            OverlayMetadata metadata,
            IReadOnlyDictionary<uint, uint> replyAliasMap,
            IEnumerable<uint> textIds,
            IReadOnlyDictionary<uint, string> customI18nTexts,
            object extraPayload = null)
        {
            NpcTemplateId = npcTemplateId;
            NpcKind = npcKind;
            SceneKey = sceneKey;
            QuestState = questState;
            PriorityApplied = priorityApplied;
            MessageSeqId = messageSeqId;
            MessageI18nId = messageI18nId;
            // The client treats a non-empty resolvedText as authoritative and
            // does not fall back to the I18n overlay. Keep the missing marker
            // out of the packet so the client can resolve TextId instead.
            ResolvedText = NormalizeResolvedText(resolvedText);
            Parameters = parameters ?? new List<string>(0);
            Replies = replies ?? new List<OverlayReply>(0);
            MatchedConditions = matchedConditions ?? new List<NpcDialogScene.NpcDialogCondition>(0);
            Metadata = metadata;
            ReplyAliasMap = replyAliasMap ?? new Dictionary<uint, uint>();
            TextIds = textIds?.Distinct().ToList() ?? new List<uint>();
            CustomI18nTexts = customI18nTexts ?? new Dictionary<uint, string>();
            ExtraPayload = extraPayload;
        }

        public int NpcTemplateId { get; }

        public string NpcKind { get; }

        public string SceneKey { get; }

        public string QuestState { get; }

        public int PriorityApplied { get; }

        public int MessageSeqId { get; }

        public int MessageI18nId { get; }

        public string ResolvedText { get; }

        public IReadOnlyList<string> Parameters { get; }

        public IReadOnlyList<OverlayReply> Replies { get; }

        public IReadOnlyList<NpcDialogScene.NpcDialogCondition> MatchedConditions { get; }

        public OverlayMetadata Metadata { get; }

        public IReadOnlyDictionary<uint, uint> ReplyAliasMap { get; }

        public IReadOnlyCollection<uint> TextIds { get; }

        public IReadOnlyDictionary<uint, string> CustomI18nTexts { get; }

        public object ExtraPayload { get; }

        private static string NormalizeResolvedText(string resolvedText)
        {
            if (string.IsNullOrWhiteSpace(resolvedText) ||
                string.Equals(resolvedText, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            return resolvedText;
        }

        public static NpcDialogOverlayPacket FromScene(
            NpcDialogProfile profile,
            NpcDialogScene scene,
            string questState,
            IReadOnlyList<NpcDialogScene.NpcDialogCondition> matchedConditions,
            IReadOnlyList<string> parametersOverride = null)
        {
            if (profile == null || scene == null)
                return null;

            var aliasMap = new Dictionary<uint, uint>();
            var replies = scene.Replies ?? new List<NpcDialogReply>(0);
            var overlayReplies = new List<OverlayReply>(replies.Count);
            foreach (var reply in replies)
            {
                var runtime = (uint)reply.RuntimeId;
                var text = (uint)reply.ReplyLangId;
                if (!aliasMap.ContainsKey(runtime))
                {
                    aliasMap[runtime] = text;
                }

                 var resolvedReplyText = TextManager.Instance.GetText(text);
                 var actionJson = reply.Action?.Raw != null ? (JObject)reply.Action.Raw.DeepClone() : new JObject();
                 overlayReplies.Add(new OverlayReply(
                     reply.RuntimeId,
                     reply.ReplyLangId,
                     resolvedReplyText ?? string.Empty,
                     actionJson,
                     true));
            }

            var textIds = replies.Select(r => (uint)r.ReplyLangId)
                .Concat(new[] { (uint)scene.MessageLangId })
                .ToList();

            var resolvedSceneText = TextManager.Instance.GetText((uint)scene.MessageLangId) ?? string.Empty;
            var normalizedQuestState = !string.IsNullOrWhiteSpace(questState)
                ? questState
                : "default";

            var metadataSource = profile.PublicationMetadata;
            var metadata = new OverlayMetadata(
                metadataSource != null && metadataSource.ProfileId != 0
                    ? metadataSource.ProfileId
                    : profile.Profile.TemplateId,
                !string.IsNullOrEmpty(metadataSource?.PublishedVersion)
                    ? metadataSource.PublishedVersion
                    : "unpublished",
                metadataSource?.PublishedAt ?? profile.UpdatedAt);

            return new NpcDialogOverlayPacket(
                profile.Profile.TemplateId,
                profile.Profile.Kind,
                scene.SceneKey,
                normalizedQuestState,
                scene.PriorityApplied,
                scene.Id,
                scene.MessageLangId,
                resolvedSceneText,
                parametersOverride ?? scene.Parameters,
                overlayReplies,
                matchedConditions,
                metadata,
                aliasMap,
                textIds,
                null);
        }

        public sealed class OverlayReply
        {
            public OverlayReply(int replyId, int textId, string resolvedText, JObject actionJson, bool isAvailable)
            {
                ReplyId = replyId;
                TextId = textId;
                ResolvedText = NormalizeResolvedText(resolvedText);
                ActionJson = actionJson ?? new JObject();
                IsAvailable = isAvailable;
            }

            public int ReplyId { get; }

            public int TextId { get; }

            public string ResolvedText { get; }

            public JObject ActionJson { get; }

            public bool IsAvailable { get; }
        }

        public sealed class OverlayMetadata
        {
            public OverlayMetadata(int profileId, string publishedVersion, DateTime publishedAt)
            {
                ProfileId = profileId;
                PublishedVersion = string.IsNullOrWhiteSpace(publishedVersion) ? "unpublished" : publishedVersion;
                PublishedAt = publishedAt;
            }

            public int ProfileId { get; }

            public string PublishedVersion { get; }

            public DateTime PublishedAt { get; }

            public string PublishedAtIso => PublishedAt.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Create a dynamic dialog packet (for bounty boards, etc.)
        /// Used when dialog content is generated at runtime rather than from DB profiles.
        /// </summary>
        public static NpcDialogOverlayPacket CreateDynamic(
            int npcTemplateId,
            string sceneKey,
            int messageI18nId,
            string resolvedText,
            IReadOnlyList<OverlayReply> replies,
            IReadOnlyDictionary<uint, string> i18nTexts = null,
            object extraPayload = null)
        {
            var aliasMap = new Dictionary<uint, uint>();
            var textIds = new List<uint> { (uint)messageI18nId };

            foreach (var reply in replies)
            {
                var runtime = (uint)reply.ReplyId;
                var text = (uint)reply.TextId;
                if (!aliasMap.ContainsKey(runtime))
                    aliasMap[runtime] = text;
                if (!textIds.Contains(text))
                    textIds.Add(text);
            }

            var metadata = new OverlayMetadata(npcTemplateId, "dynamic", DateTime.UtcNow);

            return new NpcDialogOverlayPacket(
                npcTemplateId,
                "bounty_board",
                sceneKey,
                "default",
                0,  // priorityApplied
                0,  // messageSeqId
                messageI18nId,
                resolvedText,
                new List<string>(0),  // parameters
                replies,
                new List<NpcDialogScene.NpcDialogCondition>(0),
                metadata,
                aliasMap,
                textIds,
                i18nTexts,
                extraPayload);
        }
    }
}

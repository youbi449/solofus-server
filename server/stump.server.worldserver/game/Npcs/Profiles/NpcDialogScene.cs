using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcDialogScene
    {
        private static readonly Regex QuestSceneRegex = new Regex(@"^quest:(\d+):([a-zA-Z\-]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public NpcDialogScene(
            int id,
            int npcTemplateId,
            string sceneKey,
            int messageLangId,
            IReadOnlyList<string> parameters,
            IReadOnlyList<NpcDialogReply> replies,
            int? priorityOverride,
            int defaultOrder,
            string questStage,
            string conditionsJson,
            bool isEnabled)
        {
            Id = id;
            NpcTemplateId = npcTemplateId;
            SceneKey = sceneKey;
            MessageLangId = messageLangId;
            Parameters = parameters ?? new List<string>(0);
            Replies = replies?.OrderBy(r => r.Order).ToList() ?? new List<NpcDialogReply>(0);
            PriorityOverride = priorityOverride;

            Stage = ResolveStage(sceneKey, questStage);
            QuestId = ResolveQuestId(sceneKey);

            DefaultOrder = NormalizeDefaultOrder(defaultOrder, Stage);
            PriorityApplied = DefaultOrder + (PriorityOverride ?? 0);

            Conditions = ParseConditions(conditionsJson);
            IsEnabled = isEnabled;
        }

        public int Id { get; }

        public int NpcTemplateId { get; }

        public string SceneKey { get; }

        public int MessageLangId { get; }

        public IReadOnlyList<string> Parameters { get; }

        public IReadOnlyList<NpcDialogReply> Replies { get; }

        public int? PriorityOverride { get; }

        public int DefaultOrder { get; }

        public int PriorityApplied { get; }

        public OverlayQuestStage Stage { get; }

        public int? QuestId { get; }

        public bool IsEnabled { get; }

        public IReadOnlyList<NpcDialogCondition> Conditions { get; }

        public bool IsQuestScene => QuestId.HasValue;

        public static IReadOnlyList<string> ParseParameters(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<string>(0);

            try
            {
                var token = JToken.Parse(json);
                if (token is JArray array)
                {
                    return array.Values<string>().Where(val => val != null).ToList();
                }
            }
            catch
            {
                // ignored – fallback to empty list
            }

            return new List<string>(0);
        }

        private static int? ResolveQuestId(string sceneKey)
        {
            if (string.IsNullOrEmpty(sceneKey))
                return null;

            var match = QuestSceneRegex.Match(sceneKey);
            if (!match.Success)
                return null;

            if (!int.TryParse(match.Groups[1].Value, out var questId) || questId <= 0)
                return null;

            return questId;
        }

        private static OverlayQuestStage ResolveStage(string sceneKey, string declaredStage)
        {
            var stage = ParseStage(declaredStage);
            if (stage != OverlayQuestStage.Unknown)
                return stage;

            if (string.IsNullOrEmpty(sceneKey))
                return OverlayQuestStage.Unknown;

            var match = QuestSceneRegex.Match(sceneKey);
            if (!match.Success)
                return OverlayQuestStage.Unknown;

            return ParseStage(match.Groups[2].Value);
        }

        private static OverlayQuestStage ParseStage(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return OverlayQuestStage.Unknown;

            var token = value.Trim();
            token = token.Trim().ToLowerInvariant();

            switch (token)
            {
                case "start":
                    return OverlayQuestStage.Start;
                case "progress":
                    return OverlayQuestStage.Progress;
                case "turnin":
                case "turn-in":
                case "turninphase":
                    return OverlayQuestStage.TurnIn;
                case "post":
                    return OverlayQuestStage.Post;
                case "default":
                    return OverlayQuestStage.Default;
                case "custom":
                    return OverlayQuestStage.Custom;
                default:
                    return OverlayQuestStage.Unknown;
            }
        }

        private static int NormalizeDefaultOrder(int declaredOrder, OverlayQuestStage stage)
        {
            var order = declaredOrder;
            if (order == 0)
            {
                order = GetDefaultOrder(stage);
            }

            if (order < 0)
                order = 0;

            return order;
        }

        private static int GetDefaultOrder(OverlayQuestStage stage)
        {
            switch (stage)
            {
                case OverlayQuestStage.TurnIn:
                    return 400;
                case OverlayQuestStage.Progress:
                    return 300;
                case OverlayQuestStage.Start:
                    return 200;
                case OverlayQuestStage.Post:
                    return 100;
                case OverlayQuestStage.Default:
                    return 0;
                case OverlayQuestStage.Custom:
                    return 50;
                default:
                    return 0;
            }
        }

        private static IReadOnlyList<NpcDialogCondition> ParseConditions(string conditionsJson)
        {
            if (string.IsNullOrWhiteSpace(conditionsJson))
                return new List<NpcDialogCondition>(0);

            try
            {
                var token = JToken.Parse(conditionsJson);
                if (token is JArray array)
                {
                    var list = new List<NpcDialogCondition>(array.Count);
                    foreach (var element in array)
                    {
                        var obj = element as JObject;
                        if (obj == null)
                            continue;

                        var type = obj.Value<string>("type");
                        if (string.IsNullOrWhiteSpace(type))
                            continue;

                        var value = obj.ContainsKey("value") ? obj["value"] : null;
                        list.Add(new NpcDialogCondition(type, value != null ? value.DeepClone() : null));
                    }

                    return list;
                }
            }
            catch
            {
                // ignored
            }

            return new List<NpcDialogCondition>(0);
        }

        public enum OverlayQuestStage
        {
            Unknown = 0,
            Start,
            Progress,
            TurnIn,
            Post,
            Default,
            Custom
        }

        public sealed class NpcDialogCondition
        {
            public NpcDialogCondition(string type, JToken value)
            {
                Type = type;
                Value = value;
            }

            public string Type { get; }

            public JToken Value { get; }
        }
    }
}

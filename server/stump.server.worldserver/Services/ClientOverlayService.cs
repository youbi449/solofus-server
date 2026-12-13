using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Drawing;
using System.Threading;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Quests;
using Stump.Server.WorldServer.Game.Quests.Objectives;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Database.Items.Templates;
using NLog;
using Stump.Core.I18N;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers;
using Stump.Server.WorldServer.Services.ClientOverlays;

namespace Stump.Server.WorldServer.Services
{
    // NOTE: Keep C# 7.3 / .NET 4.6.1 compatible (no newer language features)
    public sealed class ClientOverlayService
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static readonly ClientOverlayService _instance = new ClientOverlayService();
        private readonly IClientOverlayPublisher m_publisher;
        public static ClientOverlayService Instance { get { return _instance; } }

        // Maximum chunk size in bytes (~300KB to stay safely under 512KB buffer limit)
        private const int MaxChunkSize = 300 * 1024;
        private const int PrudentyNpcId = 2881;
        private const string PrudentyUnsafeLook = "{3200}";
        private const string PrudentyFallbackLook = "{3279|||85}";

        private sealed class CustomItemOverlayText
        {
            public uint NameId;
            public string Name;
            public uint DescriptionId;
            public string Description;
            public int? TypeId;
            public int? IconId;
        }

        private sealed class ObjectiveTypeFallback
        {
            public uint NameId;
            public string DefaultText;
            public string EnglishText;
        }

        private static readonly Dictionary<int, ObjectiveTypeFallback> ObjectiveTypeFallbacks = new Dictionary<int, ObjectiveTypeFallback>
        {
            {
                (int)QuestObjectiveTypeEnum.NPC_TALK_BACK,
                new ObjectiveTypeFallback
                {
                    NameId = 999009u,
                    DefaultText = "Retourner voir #1",
                    EnglishText = "Return to see #1"
                }
            }
        };
        private static readonly Dictionary<uint, ObjectiveTypeFallback> ObjectiveTypeFallbacksByNameId = ObjectiveTypeFallbacks.Values
            .Where(fallback => fallback != null && fallback.NameId != 0)
            .ToDictionary(fallback => fallback.NameId, fallback => fallback);

        private static readonly Dictionary<int, CustomItemOverlayText> BountyTreasureOverlayTexts = new Dictionary<int, CustomItemOverlayText>
        {
            {
                31701,
                new CustomItemOverlayText
                {
                    NameId = 317001u,
                    Name = "Trésor Poussiéreux",
                    DescriptionId = 317011u,
                    Description = "Un coffre contenant des récompenses modestes. Utilisez-le pour découvrir son contenu.",
                    TypeId = 100,
                    IconId = 24044
                }
            },
            {
                31702,
                new CustomItemOverlayText
                {
                    NameId = 317002u,
                    Name = "Trésor Modeste",
                    DescriptionId = 317012u,
                    Description = "Un coffre contenant des récompenses intéressantes. Utilisez-le pour découvrir son contenu.",
                    TypeId = 100,
                    IconId = 94023
                }
            },
            {
                31703,
                new CustomItemOverlayText
                {
                    NameId = 317003u,
                    Name = "Trésor Radieux",
                    DescriptionId = 317013u,
                    Description = "Un coffre brillant contenant des récompenses de valeur. Utilisez-le pour découvrir son contenu.",
                    TypeId = 100,
                    IconId = 172001
                }
            },
            {
                31704,
                new CustomItemOverlayText
                {
                    NameId = 317004u,
                    Name = "Trésor Légendaire",
                    DescriptionId = 317014u,
                    Description = "Un coffre légendaire contenant des récompenses exceptionnelles. Utilisez-le pour découvrir son contenu.",
                    TypeId = 100,
                    IconId = 172010
                }
            }
        };

        private static ushort ToClientObjectiveId(int objectiveId)
        {
            // QuestObjectiveInformations.ObjectiveId est un ushort (VarUShort côté protocole).
            // Beaucoup d'objectifs custom dépassent 65535 ; on applique donc un alias sûr
            // pour que l'overlay et les messages partagent le même identifiant client.
            return (ushort)(objectiveId & 0xFFFF);
        }

        private ClientOverlayService()
            : this(ClientOverlayPublisher.Instance)
        {
        }

        internal ClientOverlayService(IClientOverlayPublisher publisher)
        {
            if (publisher == null)
                throw new ArgumentNullException(nameof(publisher));

            m_publisher = publisher;
        }

        public bool TryGetObjectiveTypeFallback(int typeId, out uint nameId)
        {
            ObjectiveTypeFallback fallback;
            if (ObjectiveTypeFallbacks.TryGetValue(typeId, out fallback) && fallback != null && fallback.NameId != 0)
            {
                nameId = fallback.NameId;
                return true;
            }

            nameId = 0;
            return false;
        }

        private static bool TryGetFallbackText(uint nameId, out string text)
        {
            ObjectiveTypeFallback fallback;
            if (!ObjectiveTypeFallbacksByNameId.TryGetValue(nameId, out fallback) || fallback == null)
            {
                text = null;
                return false;
            }

            var language = Stump.Core.I18N.Languages.French;
            try
            {
                language = TextManager.Instance.GetDefaultLanguage();
            }
            catch
            {
                // TextManager not initialized yet; default to French fallback
            }

            switch (language)
            {
                case Stump.Core.I18N.Languages.English:
                    text = !string.IsNullOrEmpty(fallback.EnglishText) ? fallback.EnglishText : fallback.DefaultText;
                    break;
                default:
                    text = fallback.DefaultText;
                    break;
            }

            return !string.IsNullOrEmpty(text);
        }

        // Build and send I18n pairs override to the client using RawDataMessage
        public void SendI18nPairs(WorldClient client, IEnumerable<uint> textIds, bool refreshMissing = true)
        {
            if (client == null || textIds == null)
                return;

            var pairs = new List<I18nPair>();
            foreach (var id in textIds)
            {
                if (id == 0)
                    continue;
                var text = TextManager.Instance.GetText(id);
                var isMissing = string.IsNullOrEmpty(text) || string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal);
                if (isMissing && refreshMissing)
                {
                    // Force reload if missing to ensure we have the latest data from DB
                    TextManager.Instance.InvalidateText(id);
                    text = TextManager.Instance.GetText(id);
                    isMissing = string.IsNullOrEmpty(text) || string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal);
                }

                if (isMissing)
                {
                    string fallbackText;
                    if (!TryGetFallbackText(id, out fallbackText) || string.IsNullOrEmpty(fallbackText))
                    {
                        if (!TryResolveCrossLanguageFallback(id, out fallbackText) || string.IsNullOrEmpty(fallbackText))
                        {
                            continue;
                        }
                        text = fallbackText;
                        logger.Debug("ClientOverlay: Using cross-language fallback i18n text for id {0}", id);
                    }
                    else
                    {
                        text = fallbackText;
                        logger.Debug("ClientOverlay: Using fallback i18n text for id {0}", id);
                    }
                }
                pairs.Add(new I18nPair { Id = id, Text = TextEncodingRepair.NormalizeVisibleText(text) });
            }

            if (pairs.Count == 0)
                return;

            // Split into chunks to avoid exceeding buffer limits
            SendI18nPairsChunked(client, pairs);
        }

        public void SendI18nPairs(WorldClient client, IReadOnlyDictionary<uint, string> textMap, string logContext = null)
        {
            if (client == null || textMap == null || textMap.Count == 0)
                return;

            var pairs = new List<I18nPair>();
            foreach (var kvp in textMap)
            {
                var id = kvp.Key;
                var text = kvp.Value;
                if (id == 0 || string.IsNullOrEmpty(text))
                    continue;

                pairs.Add(new I18nPair { Id = id, Text = TextEncodingRepair.NormalizeVisibleText(text) });
            }

            if (pairs.Count == 0)
                return;

            SendI18nPairsChunked(client, pairs);

            var ids = pairs.Count <= 10
                ? string.Join(",", pairs.Select(p => p.Id.ToString()).ToArray())
                : string.Format("{0}...({1} items)", pairs[0].Id, pairs.Count);

            if (!string.IsNullOrEmpty(logContext))
            {
                logger.Debug("ClientOverlay: Sent custom I18n pairs ({0}): [{1}]", logContext, ids);
            }
            else
            {
                logger.Debug("ClientOverlay: Sent custom I18n pairs: [{0}]", ids);
            }
        }

        private void SendI18nPairsChunked(WorldClient client, List<I18nPair> pairs)
        {
            var chunks = SplitI18nPairsIntoChunks(pairs);
            var totalChunks = chunks.Count;

            for (int chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
            {
                var chunkPairs = chunks[chunkIndex];
                var json = BuildI18nPairsJson(chunkPairs);
                var payload = "SOLOFUS_I18N:" + json;
                var bytes = Encoding.UTF8.GetBytes(payload);

                var ids = chunkPairs.Count <= 10
                    ? string.Join(",", chunkPairs.Select(p => p.Id.ToString()).ToArray())
                    : string.Format("{0}...({1} items)", chunkPairs[0].Id, chunkPairs.Count);

                if (totalChunks > 1)
                {
                    logger.Debug("ClientOverlay: Sending I18n pairs chunk {0}/{1}: [{2}] ({3} bytes)",
                        chunkIndex + 1, totalChunks, ids, bytes.Length);
                }
                else
                {
                    logger.Debug("ClientOverlay: Sending I18n pairs: [{0}] ({1} bytes)", ids, bytes.Length);
                }

                try
                {
                    m_publisher.Publish(client, ClientOverlayPublication.I18n(json));
                }
                catch (Exception ex)
                {
                    logger.Error(ex, "ClientOverlay: Failed to send I18n pairs chunk {0}/{1} ({2} bytes)",
                        chunkIndex + 1, totalChunks, bytes.Length);
                    throw;
                }
            }
        }

        private List<List<I18nPair>> SplitI18nPairsIntoChunks(List<I18nPair> pairs)
        {
            var chunks = new List<List<I18nPair>>();
            var currentChunk = new List<I18nPair>();
            int currentSize = 50; // Base JSON overhead: {"pairs":[]}

            foreach (var pair in pairs)
            {
                // Estimate size: {"id":XXXX,"text":"..."}, + UTF-8 expansion factor
                var pairSize = (int)((20 + (pair.Text?.Length ?? 0)) * 1.2);

                if (currentChunk.Count > 0 && currentSize + pairSize > MaxChunkSize)
                {
                    chunks.Add(currentChunk);
                    currentChunk = new List<I18nPair>();
                    currentSize = 50;
                }

                currentChunk.Add(pair);
                currentSize += pairSize;
            }

            if (currentChunk.Count > 0)
            {
                chunks.Add(currentChunk);
            }

            return chunks;
        }

        /// <summary>
        /// Send I18n pairs with custom text directly (for dynamic content like bounty names)
        /// </summary>
        public void SendI18nPairs(WorldClient client, Dictionary<uint, string> customTextPairs)
        {
            if (client == null || customTextPairs == null || customTextPairs.Count == 0)
                return;

            var pairs = new List<I18nPair>();
            foreach (var kvp in customTextPairs)
            {
                if (kvp.Key == 0 || string.IsNullOrEmpty(kvp.Value))
                    continue;

                pairs.Add(new I18nPair { Id = kvp.Key, Text = TextEncodingRepair.NormalizeVisibleText(kvp.Value) });
            }

            if (pairs.Count == 0)
                return;

            SendI18nPairsChunked(client, pairs);
        }

        public void SendI18nPairs(
            WorldClient client,
            IEnumerable<KeyValuePair<uint, uint>> aliasMappings,
            string logContext = null,
            IReadOnlyDictionary<uint, string> sourceTextOverrides = null)
        {
            if (client == null || aliasMappings == null)
                return;

            var pairs = new List<I18nPair>();
            foreach (var mapping in aliasMappings)
            {
                var aliasId = mapping.Key;
                var sourceId = mapping.Value;

                if (aliasId == 0 || sourceId == 0)
                    continue;

                string text;
                if (sourceTextOverrides != null &&
                    sourceTextOverrides.TryGetValue(sourceId, out var customText) &&
                    !string.IsNullOrEmpty(customText))
                {
                    text = customText;
                }
                else
                {
                    text = TextManager.Instance.GetText(sourceId);
                    if (string.IsNullOrEmpty(text) || string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                    {
                        string fallbackText;
                        if (!TryGetFallbackText(sourceId, out fallbackText) || string.IsNullOrEmpty(fallbackText))
                        {
                            if (!TryResolveCrossLanguageFallback(sourceId, out fallbackText) || string.IsNullOrEmpty(fallbackText))
                            {
                                logger.Debug("ClientOverlay: Skipping alias {0}->{1} because source text is missing", aliasId, sourceId);
                                continue;
                            }
                            text = fallbackText;
                            logger.Debug("ClientOverlay: Using cross-language fallback i18n text for alias {0}->{1}", aliasId, sourceId);
                        }
                        else
                        {
                            text = fallbackText;
                            logger.Debug("ClientOverlay: Using fallback i18n text for alias {0}->{1}", aliasId, sourceId);
                        }
                    }
                }

                pairs.Add(new I18nPair { Id = aliasId, Text = TextEncodingRepair.NormalizeVisibleText(text) });
            }

            if (pairs.Count == 0)
                return;

            var json = BuildI18nPairsJson(pairs);
            var payload = "SOLOFUS_I18N:" + json;
            var bytes = Encoding.UTF8.GetBytes(payload);

            var ids = string.Join(",", pairs.Select(p => p.Id.ToString()).ToArray());
            if (!string.IsNullOrEmpty(logContext))
            {
                logger.Debug("ClientOverlay: Sending I18n alias pairs ({0}): [{1}] ({2} bytes)", logContext, ids, bytes.Length);
            }
            else
            {
                logger.Debug("ClientOverlay: Sending I18n alias pairs: [{0}] ({1} bytes)", ids, bytes.Length);
            }

            m_publisher.Publish(client, ClientOverlayPublication.I18n(json));
        }

        public void SendNpcDialogOverlay(WorldClient client, Game.Npcs.Profiles.NpcDialogOverlayPacket packet)
        {
            if (client == null || packet == null)
                return;

            var sceneObject = new Dictionary<string, object>
            {
                { "templateId", packet.NpcTemplateId },
                { "kind", packet.NpcKind ?? "dialogue" },
                { "sceneKey", packet.SceneKey },
                { "questState", packet.QuestState },
                { "priorityApplied", packet.PriorityApplied },
                { "textId", packet.MessageI18nId },
                { "resolvedText", packet.ResolvedText },
                { "messageSeqId", packet.MessageSeqId },
                { "messageI18nId", packet.MessageI18nId },
                { "parameters", packet.Parameters?.Count > 0 ? packet.Parameters.Cast<object>().ToArray() : new object[0] },
                {
                    "conditionsMatched",
                    packet.MatchedConditions != null && packet.MatchedConditions.Count > 0
                        ? packet.MatchedConditions.Select(condition => (object)new Dictionary<string, object>
                        {
                            { "type", condition.Type },
                            { "value", ConvertJTokenToObject(condition.Value) }
                        }).ToArray()
                        : new object[0]
                },
                {
                    "replies",
                    packet.Replies?.Count > 0
                        ? packet.Replies.Select(reply => (object)new Dictionary<string, object>
                        {
                            { "replyId", reply.ReplyId },
                            { "textId", reply.TextId },
                            { "resolvedText", reply.ResolvedText },
                            { "actionJson", ConvertJTokenToObject(reply.ActionJson) },
                            { "isAvailable", reply.IsAvailable }
                        }).ToArray()
                        : new object[0]
                },
                {
                    "metadata",
                    new Dictionary<string, object>
                    {
                        { "profileId", packet.Metadata?.ProfileId ?? packet.NpcTemplateId },
                        { "publishedVersion", packet.Metadata?.PublishedVersion ?? "unpublished" },
                        { "publishedAt", packet.Metadata != null ? packet.Metadata.PublishedAtIso : DateTime.UtcNow.ToString("o") }
                    }
                }
            };
            if (packet.ExtraPayload != null)
                sceneObject["extra"] = packet.ExtraPayload;

            var items = new List<OverlayItem>
            {
                new OverlayItem
                {
                    Id = (uint)packet.NpcTemplateId,
                    Obj = sceneObject
                }
            };

            SendOverlay(client, "NpcDialog", items);
            logger.Info("ClientOverlay: Sent NpcDialog overlay for NPC template {0}", packet.NpcTemplateId);
            ReplyParserLogger.LogOverlayDiagnostics(client?.Character, packet);

            // The legacy dialog UI reads the reply label from Npc.dialogReplies
            // before it consults the NpcDialog overlay. Keep that client record
            // in sync with the dynamic reply ids sent just below.
            // An overlay replaces the complete client Npc object. Preserve the
            // click action and display data, otherwise the NPC becomes inert
            // after this dialog is closed.
            var npcTemplate = NpcManager.Instance.GetNpcTemplate(packet.NpcTemplateId);
            var npcActionTypes = new List<int>();
            if (npcTemplate?.ActionsIds != null)
            {
                foreach (var actionId in npcTemplate.ActionsIds)
                {
                    var action = NpcManager.Instance.GetNpcAction((int)actionId);
                    if (action?.ActionType == null)
                        continue;

                    foreach (var actionType in action.ActionType)
                        npcActionTypes.Add((int)actionType);
                }
            }

            var npcObject = new Dictionary<string, object>
            {
                { "id", packet.NpcTemplateId },
                { "nameId", npcTemplate?.NameId ?? 0 },
                { "gender", npcTemplate?.Gender ?? 0 },
                { "look", npcTemplate?.LookAsString ?? string.Empty },
                { "tokenShop", npcTemplate?.TokenShop ?? 0 },
                { "actions", npcActionTypes.Distinct().Cast<object>().ToArray() },
                { "tooltipVisible", true },
                {
                    "dialogReplies",
                    packet.Replies?.Count > 0
                        ? packet.Replies.Select(reply => (object)new object[] { reply.ReplyId, reply.TextId }).ToArray()
                        : new object[0]
                }
            };

            EnsureNpcOverlayClickable(npcObject);

            var npcItems = new List<OverlayItem>
            {
                new OverlayItem
                {
                    Id = (uint)packet.NpcTemplateId,
                    Obj = npcObject
                }
            };

            SendOverlay(client, "Npcs", npcItems);

            // Also publish a minimal NpcMessages overlay entry to keep legacy client flow happy
            var npcMessageObj = new Dictionary<string, object>
            {
                { "id", packet.MessageSeqId },
                { "messageId", packet.MessageI18nId },
                { "npcId", packet.NpcTemplateId },
                { "messageParams", packet.Parameters?.Count > 0 ? packet.Parameters.Cast<object>().ToArray() : new object[0] }
            };

            var messageItems = new List<OverlayItem>
            {
                new OverlayItem
                {
                    Id = (uint)packet.MessageI18nId,
                    Obj = npcMessageObj
                }
            };

            SendOverlay(client, "NpcMessages", messageItems);
            logger.Info("ClientOverlay: Sent NpcMessages overlay with ID={0} (MessageSeqId={1}, MessageI18nId={2})",
                packet.MessageI18nId, packet.MessageSeqId, packet.MessageI18nId);

            if (packet.CustomI18nTexts != null && packet.CustomI18nTexts.Count > 0)
            {
                SendI18nPairs(client, packet.CustomI18nTexts, "NpcDialogCustom");
            }

            if (packet.TextIds != null && packet.TextIds.Count > 0)
            {
                var textIds = packet.TextIds;
                if (packet.CustomI18nTexts != null && packet.CustomI18nTexts.Count > 0)
                {
                    textIds = packet.TextIds
                        .Where(id => !packet.CustomI18nTexts.ContainsKey(id))
                        .ToList();
                }

                if (textIds.Count > 0)
                {
                    SendI18nPairs(client, textIds);
                }
            }

            if (packet.ReplyAliasMap != null && packet.ReplyAliasMap.Count > 0)
            {
                SendI18nPairs(client, packet.ReplyAliasMap, "NpcDialog", packet.CustomI18nTexts);

                var replyIds = packet.Replies != null
                    ? new HashSet<uint>(packet.Replies.Select(r => (uint)r.ReplyId))
                    : new HashSet<uint>();

                foreach (var runtimeId in replyIds)
                {
                    if (!packet.ReplyAliasMap.ContainsKey(runtimeId))
                    {
                        logger.Warn("ClientOverlay: Reply runtimeId {0} missing alias pair in overlay packet for npc {1}", runtimeId, packet.NpcTemplateId);
                    }
                }
            }
        }

        private static object ConvertJTokenToObject(JToken token)
        {
            if (token == null)
                return null;

            switch (token.Type)
            {
                case JTokenType.Object:
                    var dict = new Dictionary<string, object>();
                    foreach (var property in ((JObject)token).Properties())
                    {
                        dict[property.Name] = ConvertJTokenToObject(property.Value);
                    }
                    return dict;
                case JTokenType.Array:
                    return token.Select(ConvertJTokenToObject).ToArray();
                case JTokenType.Integer:
                    return token.Value<long>();
                case JTokenType.Float:
                    return token.Value<double>();
                case JTokenType.Boolean:
                    return token.Value<bool>();
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return null;
                case JTokenType.String:
                case JTokenType.Guid:
                case JTokenType.TimeSpan:
                case JTokenType.Uri:
                default:
                    return token.ToString();
            }
        }

        private bool TryResolveCrossLanguageFallback(uint id, out string text)
        {
            text = null;

            var defaultLanguage = TextManager.Instance.GetDefaultLanguage();
            var languagesToTry = new List<Languages>
            {
                Languages.French,
                Languages.English,
                Languages.Spanish,
                Languages.German,
                Languages.Italian,
                Languages.Portugese,
                Languages.Russish
            };

            for (int i = languagesToTry.Count - 1; i >= 0; i--)
            {
                if (languagesToTry[i] == defaultLanguage)
                    languagesToTry.RemoveAt(i);
            }

            languagesToTry.Insert(0, defaultLanguage);

            foreach (var language in languagesToTry.Distinct())
            {
                var candidate = TextManager.Instance.GetText(id, language);
                if (!string.IsNullOrEmpty(candidate) && !string.Equals(candidate, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                {
                    text = candidate;
                    return true;
                }
            }

            return false;
        }

        // Send a Quests overlay for the provided quest templates
        public void SendQuestOverlay(WorldClient client, IEnumerable<QuestTemplate> quests)
        {
            if (client == null || quests == null)
                return;

            var items = new List<OverlayItem>();
            foreach (var q in quests)
            {
                if (q == null)
                    continue;
                var obj = new Dictionary<string, object>();
                obj["id"] = q.Id;
                obj["nameId"] = q.NameId;
                if (q.StepIds != null)
                    obj["stepIds"] = q.StepIds.Cast<object>().ToArray();
                obj["categoryId"] = q.CategoryId;
                obj["repeatType"] = q.RepeatType;
                obj["repeatLimit"] = q.RepeatLimit;
                obj["isDungeonQuest"] = q.IsDungeonQuest;
                obj["levelMin"] = q.LevelMin;
                obj["levelMax"] = q.LevelMax;
                obj["isPartyQuest"] = q.IsPartyQuest;
                if (!string.IsNullOrEmpty(q.StartCriterionStr))
                    obj["startCriterion"] = q.StartCriterionStr;

                items.Add(new OverlayItem { Id = (uint)q.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "Quests", items);
        }

        // Send QuestSteps overlay for the provided step templates
        public void SendQuestStepsOverlay(WorldClient client, IEnumerable<QuestStepTemplate> steps)
        {
            if (client == null || steps == null)
                return;

            var items = new List<OverlayItem>();
            foreach (var s in steps)
            {
                if (s == null)
                    continue;
                var obj = new Dictionary<string, object>();
                obj["id"] = s.Id;
                obj["questId"] = s.QuestId;
                obj["nameId"] = s.NameId;
                obj["descriptionId"] = s.DescriptionId;
                obj["dialogId"] = s.DialogId;
                obj["optimalLevel"] = s.OptimalLevel;
                obj["duration"] = s.Duration;
                obj["kamasRatio"] = s.KamasRatio;
                obj["xpRatio"] = s.XpRatio;
                if (s.ObjectiveIds != null)
                    obj["objectiveIds"] = s.ObjectiveIds.Select(id => (object)ToClientObjectiveId(id)).ToArray();
                if (s.RewardsIds != null)
                    obj["rewardsIds"] = s.RewardsIds.Cast<object>().ToArray();

                items.Add(new OverlayItem { Id = (uint)s.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "QuestSteps", items);
        }

        public void SendQuestObjectivesOverlay(WorldClient client, IEnumerable<QuestObjective> objectives)
        {
            if (client == null || objectives == null)
                return;

            var objectiveTypeNameCache = new Dictionary<int, uint>();
            var items = new List<OverlayItem>();
            foreach (var questObjective in objectives)
            {
                if (questObjective == null)
                    continue;

                var o = questObjective.Template;
                if (o == null)
                    continue;

                var obj = new Dictionary<string, object>();
                var serverObjectiveId = questObjective.ObjectiveRecord != null && questObjective.ObjectiveRecord.ObjectiveId > 0
                    ? questObjective.ObjectiveRecord.ObjectiveId
                    : o.Id;
                var clientObjectiveId = ToClientObjectiveId(serverObjectiveId);
                obj["id"] = clientObjectiveId;
                obj["stepId"] = o.StepId;
                obj["typeId"] = o.TypeId;
                obj["dialogId"] = o.DialogId;
                var parms = new Dictionary<string, object>();
                var numParams = 0;
                if (o.Parameters != null)
                    numParams = o.Parameters.Length;
                parms["numParams"] = numParams;
                parms["parameter0"] = o.Parameter0;
                parms["parameter1"] = o.Parameter1;
                parms["parameter2"] = o.Parameter2;
                parms["parameter3"] = o.Parameter3;
                parms["parameter4"] = o.Parameter4;
                parms["dungeonOnly"] = o.DungeonOnly;
                obj["parameters"] = parms;

                QuestObjectiveInformations objectiveInfo = null;
                string[] dialogParams = null;
                string displayText = null;

                try
                {
                    objectiveInfo = questObjective.GetQuestObjectiveInformations();
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "ClientOverlay: Failed to get QuestObjectiveInformations for objective {0}", serverObjectiveId);
                }

                if (objectiveInfo != null && objectiveInfo.DialogParams != null && objectiveInfo.DialogParams.Length > 0)
                {
                    dialogParams = objectiveInfo.DialogParams;
                }

                if ((dialogParams == null || dialogParams.Length == 0) &&
                    (o.TypeId == (int)QuestObjectiveTypeEnum.NPC_TALK || o.TypeId == (int)QuestObjectiveTypeEnum.NPC_TALK_BACK))
                {
                    var npcName = ResolveNpcName(o.Parameter0);
                    if (!string.IsNullOrEmpty(npcName))
                    {
                        dialogParams = new[] { npcName };
                    }
                }

                if (dialogParams != null && dialogParams.Length > 0)
                {
                    var templateText = ResolveObjectiveTypeText(o.TypeId, objectiveTypeNameCache);
                    if (!string.IsNullOrEmpty(templateText))
                    {
                        displayText = FormatObjectiveText(templateText, dialogParams);
                    }

                    // Fallback: si aucun texte n'a été construit, forcer un libellé explicite
                    // pour les objectifs de type dialogue afin d'éviter l'affichage "objectifs inconnus" côté client.
                    if (string.IsNullOrEmpty(displayText) &&
                        (o.TypeId == (int)QuestObjectiveTypeEnum.NPC_TALK || o.TypeId == (int)QuestObjectiveTypeEnum.NPC_TALK_BACK))
                    {
                        var npcName = dialogParams[0];
                        displayText = string.IsNullOrWhiteSpace(npcName)
                            ? "Parler au PNJ"
                            : $"Parler à {npcName}";
                    }
                }

                // Special handling for Type 0 (NONE) where Parameter0 is the TextId
                if (string.IsNullOrEmpty(displayText) && o.TypeId == (int)QuestObjectiveTypeEnum.NONE && o.Parameter0 > 0)
                {
                    var textId = (uint)o.Parameter0;
                    var text = TextManager.Instance.GetText(textId);
                    if (string.IsNullOrEmpty(text) || string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                    {
                        string fallback;
                        if (TryGetFallbackText(textId, out fallback))
                        {
                            text = fallback;
                        }
                        else if (TryResolveCrossLanguageFallback(textId, out fallback))
                        {
                            text = fallback;
                        }
                    }

                    if (!string.IsNullOrEmpty(text) && !string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                    {
                        displayText = text;
                    }
                }

                if (dialogParams != null && dialogParams.Length > 0)
                {
                    obj["dialogParams"] = dialogParams;
                }

                // Special handling for DISCOVER_MAP and DISCOVER_AREA objectives
                if (dialogParams != null && dialogParams.Length > 0 &&
                    (o.TypeId == (int)QuestObjectiveTypeEnum.DISCOVER_MAP || o.TypeId == (int)QuestObjectiveTypeEnum.DISCOVER_AREA))
                {
                    var targetName = dialogParams[0];
                    // Force explicit text format since i18n template may not have #1 placeholder
                    if (o.TypeId == (int)QuestObjectiveTypeEnum.DISCOVER_AREA)
                    {
                        // For area objectives: "Explorer <zone name>"
                        displayText = string.IsNullOrWhiteSpace(targetName)
                            ? "Explorer une zone"
                            : $"Explorer {targetName}";
                    }
                    else
                    {
                        // For map objectives: "Aller en <coords/name>"
                        displayText = string.IsNullOrWhiteSpace(targetName)
                            ? "Aller à la position indiquée"
                            : $"Aller en {targetName}";
                    }
                }

                // Special handling for BRING_ITEMS_TO objectives (type 2)
                // Parameters: parameter0 = NPC ID, parameter1 = Item ID, parameter2 = Quantity
                if (o.TypeId == (int)QuestObjectiveTypeEnum.BRING_ITEMS_TO)
                {
                    var npcId = o.Parameter0;
                    var itemId = o.Parameter1;
                    var quantity = o.Parameter2 > 0 ? o.Parameter2 : 1;

                    var npcName = ResolveNpcName(npcId);
                    var itemName = ResolveItemName(itemId);

                    if (!string.IsNullOrEmpty(itemName) && !string.IsNullOrEmpty(npcName))
                    {
                        if (quantity > 1)
                        {
                            displayText = $"Apporter {itemName} (x{quantity}) à {npcName}";
                        }
                        else
                        {
                            displayText = $"Apporter {itemName} à {npcName}";
                        }

                        // Update dialogParams with resolved names for client
                        dialogParams = new[]
                        {
                            displayText,
                            npcName,
                            itemName,
                            quantity.ToString()
                        };
                        obj["dialogParams"] = dialogParams;
                    }
                }

                if (o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS ||
                    o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS_ONE_FIGHT ||
                    o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MULTI)
                {
                    var monsterName = dialogParams != null && dialogParams.Length > 0
                        ? dialogParams[0]
                        : null;
                    if (string.IsNullOrWhiteSpace(monsterName))
                    {
                        monsterName = ResolveMonsterToken(o.Parameter0);
                    }

                    var requiredCount = dialogParams != null && dialogParams.Length > 2
                        ? dialogParams[2]
                        : (o.Parameter1 > 0 ? o.Parameter1.ToString() : "1");

                    displayText = o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS_ONE_FIGHT
                        ? $"Eliminer {requiredCount} {monsterName} en un combat"
                        : $"Eliminer {requiredCount} {monsterName}";

                    dialogParams = new[]
                    {
                        monsterName,
                        dialogParams != null && dialogParams.Length > 1 ? dialogParams[1] : "0",
                        requiredCount
                    };
                    obj["dialogParams"] = dialogParams;
                }

                if (!string.IsNullOrEmpty(displayText))
                {
                    obj["displayText"] = displayText;
                }

                var coordX = o.CoordsX;
                var coordY = o.CoordsY;

                // Objectifs de zone: pas de pin de géolocalisation car les cibles sont réparties dans une zone
                // - DISCOVER_AREA: exploration de sous-zone
                // - DEFEAT_MONSTERS: monstres répartis dans une zone (pas une carte spécifique)
                // - DEFEAT_MONSTERS_ONE_FIGHT: idem
                var isZoneObjective = o.TypeId == (int)QuestObjectiveTypeEnum.DISCOVER_AREA
                    || o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS
                    || o.TypeId == (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS_ONE_FIGHT;

                // For zone objectives, don't provide specific coordinates
                // The client should not show a pin for these objectives
                if (!isZoneObjective && coordX == 0 && coordY == 0)
                {
                    var mapObjective = questObjective as DiscoverMapObjective;
                    if (mapObjective != null && mapObjective.Map != null)
                    {
                        coordX = mapObjective.Map.Position.X;
                        coordY = mapObjective.Map.Position.Y;
                    }
                }


                var coords = new Dictionary<string, object>();
                coords["x"] = isZoneObjective ? int.MinValue : coordX; // int.MinValue signals "no pin"
                coords["y"] = isZoneObjective ? int.MinValue : coordY;
                coords["isAreaObjective"] = isZoneObjective;
                // Include mapId so client can determine the correct worldMap for the pin
                // This is critical for quests in Incarnam vs main world
                if (o.MapId > 0)
                {
                    coords["mapId"] = o.MapId;

                    // Lookup worldMapId from database for this mapId
                    // This eliminates the need for client to have GameData for SubArea/Area/SuperArea lookups
                    try
                    {
                        var worldMapId = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Query<int>(
                            @"SELECT COALESCE(sup.WorldmapId, 1) as WorldmapId 
                              FROM world_maps_positions mp 
                              LEFT JOIN world_subareas sa ON mp.SubAreaId = sa.Id
                              LEFT JOIN world_areas ar ON sa.AreaId = ar.Id
                              LEFT JOIN world_superareas sup ON ar.SuperAreaId = sup.Id
                              WHERE mp.Id = @mapId",
                            new { mapId = o.MapId }).FirstOrDefault());

                        if (worldMapId > 0)
                        {
                            coords["worldMapId"] = worldMapId;
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Warn(ex, "Failed to lookup worldMapId for mapId {0}", o.MapId);
                    }
                }
                obj["coords"] = coords;

                // Also include mapId at root level for direct client access
                if (o.MapId > 0)
                    obj["mapId"] = o.MapId;

                // CRITICAL: Use clientObjectiveId so it matches QuestObjectiveInformations (VarUShort)
                items.Add(new OverlayItem { Id = clientObjectiveId, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "QuestObjectives", items);
        }

        public void SendQuestObjectiveTypesOverlay(WorldClient client, IEnumerable<int> typeIds)
        {
            if (client == null || typeIds == null)
                return;

            var items = new List<OverlayItem>();
            foreach (var tid in typeIds.Distinct())
            {
                if (tid <= 0)
                    continue;

                // Read nameId from DB
                uint nameId = 0;
                try
                {
                    var queryResult = WorldServer.Instance.DBAccessor.Database
                        .Query<int>("SELECT NameId FROM quests_objectives_types WHERE Id = @id", new { id = tid })
                        .FirstOrDefault();
                    if (queryResult > 0)
                    {
                        nameId = (uint)queryResult;
                    }
                }
                catch (Exception ex)
                {
                    // Server-side warn instead of sending to client chat
                    logger.Warn(ex, "Failed to read QuestObjectiveType NameId for {0}", tid);
                }

                if (nameId == 0)
                {
                    ObjectiveTypeFallback fallback;
                    if (ObjectiveTypeFallbacks.TryGetValue(tid, out fallback) && fallback != null && fallback.NameId != 0)
                    {
                        nameId = fallback.NameId;
                        logger.Debug("ClientOverlay: Using fallback NameId {0} for QuestObjectiveType {1}", nameId, tid);
                    }
                }

                var obj = new Dictionary<string, object>();
                obj["id"] = tid;
                obj["nameId"] = nameId;
                items.Add(new OverlayItem { Id = (uint)tid, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "QuestObjectiveTypes", items);
        }

        public void SendAchievementCategoriesOverlay(WorldClient client, IEnumerable<AchievementCategoryRecord> categories)
        {
            if (client == null || categories == null)
                return;

            var items = new List<OverlayItem>();
            var textIds = new HashSet<uint>();

            // Build a lookup of parent IDs to detect leaf categories with no achievements.
            var parentIds = new HashSet<uint>();
            foreach (var category in categories)
            {
                if (category != null && category.ParentId > 0)
                    parentIds.Add(category.ParentId);
            }

            foreach (var category in categories)
            {
                if (category == null)
                    continue;

                // Skip leaf categories that have no achievements of their own.
                // Parent categories (those with sub-categories) are kept so the tree
                // remains navigable even when they have no direct achievements.
                var hasAchievements = category.AchievementsIds != null && category.AchievementsIds.Length > 0;
                var hasChildren = parentIds.Contains(category.Id);

                if (!hasAchievements && !hasChildren)
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = category.Id;
                obj["nameId"] = category.NameId;
                obj["parentId"] = category.ParentId;
                obj["icon"] = category.Icon ?? string.Empty;
                obj["order"] = category.Order;
                obj["color"] = category.Color ?? string.Empty;

                if (hasAchievements)
                    obj["achievementIds"] = category.AchievementsIds.Cast<object>().ToArray();

                if (category.NameId > 0)
                    textIds.Add(category.NameId);

                items.Add(new OverlayItem { Id = category.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "AchievementCategories", items);

            if (textIds.Count > 0)
                SendI18nPairs(client, textIds);
        }

        public void SendAchievementTemplatesOverlay(WorldClient client, IEnumerable<AchievementTemplate> templates)
        {
            if (client == null || templates == null)
                return;

            var items = new List<OverlayItem>();
            var textIds = new HashSet<uint>();

            foreach (var template in templates)
            {
                if (template == null)
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = template.Id;
                obj["nameId"] = template.NameId;
                obj["categoryId"] = template.CategoryId;
                obj["descriptionId"] = template.DescriptionId;
                obj["iconId"] = template.IconId;
                obj["points"] = template.Points;
                obj["level"] = BountyAchievementRewardCalculator.IsBountyAchievement(template)
                    ? BountyAchievementRewardCalculator.GetEffectiveLevel(template)
                    : (int)template.Level;
                obj["order"] = template.Order;
                obj["kamasRatio"] = template.KamasRatio;
                obj["experienceRatio"] = template.ExperienceRatio;
                obj["kamasScaleWithPlayerLevel"] = template.KamasScaleWithPlayerLevel;

                if (template.ObjectiveIds != null && template.ObjectiveIds.Length > 0)
                    obj["objectiveIds"] = template.ObjectiveIds.Cast<object>().ToArray();

                if (template.RewardIds != null && template.RewardIds.Length > 0)
                    obj["rewardIds"] = template.RewardIds.Cast<object>().ToArray();

                if (template.NameId > 0)
                    textIds.Add(template.NameId);
                if (template.DescriptionId > 0)
                    textIds.Add(template.DescriptionId);

                items.Add(new OverlayItem { Id = template.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "Achievements", items);

            if (textIds.Count > 0)
                SendI18nPairs(client, textIds);
        }

        public void SendAchievementObjectivesOverlay(WorldClient client, IEnumerable<AchievementObjectiveRecord> objectives)
        {
            if (client == null || objectives == null)
                return;

            var items = new List<OverlayItem>();
            var textIds = new HashSet<uint>();

            foreach (var objective in objectives)
            {
                if (objective == null)
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = objective.Id;
                obj["achievementId"] = objective.AchievementId;
                obj["order"] = objective.Order;
                obj["nameId"] = objective.NameId;
                obj["criterion"] = objective.Criterion ?? string.Empty;

                if (objective.NameId > 0)
                    textIds.Add(objective.NameId);

                items.Add(new OverlayItem { Id = objective.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "AchievementObjectives", items);

            if (textIds.Count > 0)
                SendI18nPairs(client, textIds);
        }

        public void SendAchievementRewardsOverlay(WorldClient client, IEnumerable<AchievementRewardRecord> rewards)
        {
            if (client == null || rewards == null)
                return;

            var items = new List<OverlayItem>();

            foreach (var reward in rewards)
            {
                if (reward == null)
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = reward.Id;
                obj["achievementId"] = reward.AchievementId;
                obj["levelMin"] = reward.LevelMin;
                obj["levelMax"] = reward.LevelMax;
                obj["criteria"] = reward.Criteria ?? string.Empty;
                obj["kamasRatio"] = reward.KamasRatio > 0d
                    ? reward.KamasRatio
                    : (reward.Achievement != null ? reward.Achievement.KamasRatio : 0d);
                obj["experienceRatio"] = reward.ExperienceRatio > 0d
                    ? reward.ExperienceRatio
                    : (reward.Achievement != null ? reward.Achievement.ExperienceRatio : 0d);
                obj["kamasScaleWithPlayerLevel"] = reward.KamasRatio > 0d
                    ? reward.KamasScaleWithPlayerLevel
                    : (reward.Achievement != null && reward.Achievement.KamasScaleWithPlayerLevel);

                if (BountyAchievementRewardCalculator.IsBountyAchievement(reward.Achievement))
                {
                    obj["kamasRatio"] = BountyAchievementRewardCalculator.GetKamasRatio(reward.Achievement);
                    obj["experienceRatio"] = BountyAchievementRewardCalculator.GetDisplayExperienceRatio(reward.Achievement, client);
                    obj["kamasScaleWithPlayerLevel"] = false;
                }

                if (reward.ItemsReward != null && reward.ItemsReward.Length > 0)
                    obj["itemsReward"] = reward.ItemsReward.Cast<object>().ToArray();
                if (reward.ItemsQuantityReward != null && reward.ItemsQuantityReward.Length > 0)
                    obj["itemsQuantityReward"] = reward.ItemsQuantityReward.Cast<object>().ToArray();
                if (reward.EmotesReward != null && reward.EmotesReward.Length > 0)
                    obj["emotesReward"] = reward.EmotesReward.Cast<object>().ToArray();
                if (reward.SpellsReward != null && reward.SpellsReward.Length > 0)
                    obj["spellsReward"] = reward.SpellsReward.Cast<object>().ToArray();
                if (reward.TitlesReward != null && reward.TitlesReward.Length > 0)
                    obj["titlesReward"] = reward.TitlesReward.Cast<object>().ToArray();
                if (reward.OrnamentsReward != null && reward.OrnamentsReward.Length > 0)
                    obj["ornamentsReward"] = reward.OrnamentsReward.Cast<object>().ToArray();

                items.Add(new OverlayItem { Id = reward.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "AchievementRewards", items);
        }

        // Send QuestStepRewards overlay for the provided reward templates
        public void SendQuestStepRewardsOverlay(WorldClient client, QuestStepTemplate stepTemplate, IEnumerable<QuestRewardTemplate> rewards)
        {
            if (client == null || stepTemplate == null || rewards == null)
                return;

            var resolvedKamasReward = ComputeOverlayKamasReward(client, stepTemplate);
            var resolvedExperienceReward = ComputeOverlayExperienceReward(client, stepTemplate);
            var characterLevel = client?.Character != null ? client.Character.Level : 0;

            var items = new List<OverlayItem>();
            foreach (var r in rewards)
            {
                if (r == null)
                    continue;

                var safeLevelMin = r.LevelMin;
                var safeLevelMax = r.LevelMax;
                var matchesLevel = IsLevelInRewardRange(characterLevel, safeLevelMin, safeLevelMax);

                if (!matchesLevel)
                {
                    logger.Warn("ClientOverlay: QuestStepRewards {0} (questId={1}, stepId={2}) hors plage pour niveau {3} (range {4}-{5}). Plage overlay forcee a [-1,-1].",
                        r.Id, stepTemplate.QuestId, stepTemplate.Id, characterLevel, safeLevelMin, safeLevelMax);
                    safeLevelMin = -1;
                    safeLevelMax = -1;
                    matchesLevel = true;
                }

                var obj = new Dictionary<string, object>();
                obj["id"] = r.Id;
                obj["stepId"] = stepTemplate.Id;
                obj["levelMin"] = safeLevelMin;
                obj["levelMax"] = safeLevelMax;

                obj["kamasRatio"] = stepTemplate.KamasRatio;
                obj["experienceRatio"] = stepTemplate.XpRatio;
                obj["kamasScaleWithPlayerLevel"] = stepTemplate.KamasScaleWithPlayerLevel;

                if (r.ItemsReward != null && r.ItemQuantitiesReward != null && r.ItemsReward.Length == r.ItemQuantitiesReward.Length)
                {
                    // Client expects itemsReward as [[itemId, qty], [itemId, qty], ...]
                    // See Client/src/com/ankamagames/dofus/logic/common/managers/OverlayDataManager.createQuestStepReward()
                    var itemPairs = new List<object[]>();
                    for (int i = 0; i < r.ItemsReward.Length; i++)
                    {
                        itemPairs.Add(new object[] { r.ItemsReward[i], r.ItemQuantitiesReward[i] });
                    }
                    obj["itemsReward"] = itemPairs.ToArray();

                    // Keep itemQuantitiesReward for backward compatibility (some older code may still use it)
                    obj["itemQuantitiesReward"] = r.ItemQuantitiesReward.Cast<object>().ToArray();

                    logger.Debug($"SendQuestStepRewardsOverlay: RewardId={r.Id} sending {itemPairs.Count} item pairs");
                }

                if (r.EmotesReward != null)
                    obj["emotesReward"] = r.EmotesReward.Cast<object>().ToArray();
                if (r.JobsReward != null)
                    obj["jobsReward"] = r.JobsReward.Cast<object>().ToArray();
                if (r.SpellsReward != null)
                    obj["spellsReward"] = r.SpellsReward.Cast<object>().ToArray();

                obj["titlesReward"] = new object[0];

                obj["resolvedKamasReward"] = matchesLevel ? resolvedKamasReward : 0d;
                obj["resolvedExperienceReward"] = matchesLevel ? resolvedExperienceReward : 0d;

                items.Add(new OverlayItem { Id = (uint)r.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "QuestStepRewards", items);
        }

        public void SendItemsOverlay(WorldClient client, IEnumerable<ItemTemplate> templates)
        {
            if (client == null || templates == null)
                return;

            var items = new List<OverlayItem>();
            var customTexts = new Dictionary<uint, string>();
            var seen = new HashSet<int>();

            foreach (var template in templates)
            {
                if (template == null || !seen.Add(template.Id))
                    continue;

                CustomItemOverlayText customText;
                var hasCustomText = BountyTreasureOverlayTexts.TryGetValue(template.Id, out customText);
                if (!hasCustomText && BountyPvpTargetManager.IsRewardItem(template.Id))
                {
                    // Keep old localization IDs from overriding unrelated 2.73 strings.
                    customText = new CustomItemOverlayText
                    {
                        NameId = (uint)(4000000 + template.Id), Name = BountyPvpTargetManager.GetRewardItemName(template.Id),
                        DescriptionId = (uint)(4100000 + template.Id), Description = "Récompense obtenue en accomplissant une prime de guerre.",
                        // The boucane/acajou icons were removed too; retain an available galet icon.
                        IconId = template.Id == 13061 || template.Id == 13062 ? 152001 : (int?)null
                    };
                    hasCustomText = true;
                }
                var nameId = hasCustomText ? customText.NameId : template.NameId;
                var descriptionId = hasCustomText ? customText.DescriptionId : template.DescriptionId;

                var obj = new Dictionary<string, object>();
                obj["id"] = template.Id;
                obj["nameId"] = nameId;
                obj["typeId"] = hasCustomText && customText.TypeId.HasValue ? customText.TypeId.Value : (int)template.TypeId;
                obj["descriptionId"] = descriptionId;
                obj["iconId"] = hasCustomText && customText.IconId.HasValue ? customText.IconId.Value : template.IconId;
                obj["appearanceId"] = template.AppearanceId;
                obj["level"] = template.Level;
                if (BountyPvpTargetManager.IsRewardItem(template.Id))
                {
                    obj["solofusBountyReward"] = true;
                    obj["realWeight"] = template.RealWeight;
                    obj["usable"] = template.Usable;
                    obj["targetable"] = template.Targetable;
                }

                if (hasCustomText)
                {
                    customTexts[customText.NameId] = customText.Name;
                    customTexts[customText.DescriptionId] = customText.Description;
                }

                items.Add(new OverlayItem { Id = (uint)template.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "Items", items);

            if (customTexts.Count > 0)
                SendI18nPairs(client, customTexts, "BountyTreasureItems");
        }

        // Optionally send Npcs overlay (dialogMessages, dialogReplies, actions, etc.)
        public void SendNpcOverlay(WorldClient client, IEnumerable<NpcTemplate> npcs)
        {
            if (client == null || npcs == null)
                return;

            var items = new List<OverlayItem>();
            var nameIds = new HashSet<uint>();

            foreach (var n in npcs)
            {
                if (n == null)
                    continue;
                var obj = new Dictionary<string, object>();
                obj["id"] = n.Id;
                obj["nameId"] = n.NameId;
                if (n.NameId > 0)
                    nameIds.Add(n.NameId);

                if (n.DialogMessagesId != null)
                    obj["dialogMessages"] = n.DialogMessagesId.Select(row => (object)row.Cast<object>().ToArray()).ToArray();
                if (n.DialogRepliesId != null)
                    obj["dialogReplies"] = n.DialogRepliesId.Select(row => (object)row.Cast<object>().ToArray()).ToArray();

                if (n.ActionsIds != null)
                {
                    var actionTypes = new List<int>();
                    foreach (var actionId in n.ActionsIds)
                    {
                        var action = NpcManager.Instance.GetNpcAction((int)actionId);
                        if (action != null && action.ActionType != null)
                        {
                            foreach (var type in action.ActionType)
                            {
                                actionTypes.Add((int)type);
                            }
                        }
                    }
                    obj["actions"] = actionTypes.Distinct().Cast<object>().ToArray();
                }

                EnsureNpcOverlayClickable(obj);
                obj["gender"] = n.Gender;
                var look = n.LookAsString ?? string.Empty;
                if (n.Id == PrudentyNpcId && string.Equals(look, PrudentyUnsafeLook, StringComparison.Ordinal))
                {
                    logger.Warn("ClientOverlay: NPC 2881 uses unsafe look {0}; sending fallback look {1}", PrudentyUnsafeLook, PrudentyFallbackLook);
                    look = PrudentyFallbackLook;
                }

                obj["look"] = look;
                obj["tokenShop"] = n.TokenShop;

                items.Add(new OverlayItem { Id = (uint)n.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "Npcs", items);

            if (nameIds.Count > 0)
            {
                SendI18nPairs(client, nameIds);
            }
        }

        private static void EnsureNpcOverlayClickable(Dictionary<string, object> obj)
        {
            if (obj == null)
                return;

            obj["tooltipVisible"] = true;

            object raw;
            var actions = obj.TryGetValue("actions", out raw) ? raw as object[] : null;
            if (actions == null || actions.Length == 0)
                obj["actions"] = new object[] { (int)NpcActionTypeEnum.ACTION_TALK };
        }

        public void SendMonsterOverlay(WorldClient client, IEnumerable<MonsterTemplate> monsters)
        {
            if (client == null || monsters == null)
                return;

            var items = new List<OverlayItem>();
            var nameIds = new HashSet<uint>();
            var seen = new HashSet<int>();

            foreach (var monster in monsters)
            {
                if (monster == null || !seen.Add(monster.Id))
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = monster.Id;
                obj["nameId"] = monster.NameId;
                obj["gfxId"] = monster.GfxId;
                obj["race"] = monster.RaceId;
                var look = Game.Actors.RolePlay.Monsters.MonsterClientLookSafety.GetSafeLookAsString(monster);
                if (!string.Equals(look, monster.LookAsString ?? string.Empty, StringComparison.Ordinal))
                    logger.Warn("ClientOverlay: Monster {0} uses unsafe look {1}; sending fallback look {2}", monster.Id, monster.LookAsString, look);

                obj["look"] = look;
                obj["useSummonSlot"] = monster.UseSummonSlot;
                obj["useBombSlot"] = monster.UseBombSlot;
                obj["canPlay"] = monster.CanPlay;
                obj["canTackle"] = monster.CanTackle;
                obj["isBoss"] = monster.IsBoss;
                obj["grades"] = monster.Grades
                    .OrderBy(grade => grade.GradeId)
                    .Select(grade => BuildMonsterGradeOverlay(grade))
                    .Cast<object>()
                    .ToArray();
                obj["drops"] = new object[0];
                obj["temporisDrops"] = new object[0];
                obj["subareas"] = new object[0];
                obj["spells"] = monster.Spells.Cast<object>().ToArray();
                obj["favoriteSubareaId"] = 0;
                obj["isMiniBoss"] = monster.IsMiniBoss;
                obj["isQuestMonster"] = false;
                obj["correspondingMiniBossId"] = 0;
                obj["speedAdjust"] = 0;
                obj["creatureBoneId"] = 0;
                obj["canBePushed"] = monster.CanBePushed;
                obj["canBeCarried"] = true;
                obj["canUsePortal"] = true;
                obj["canSwitchPos"] = monster.CanSwitchPos;
                obj["fastAnimsFun"] = false;
                obj["incompatibleIdols"] = new object[0];
                obj["allIdolsDisabled"] = monster.AllIdolsDisabled;
                obj["dareAvailable"] = false;
                obj["incompatibleChallenges"] = monster.IncompatibleChallenges.Cast<object>().ToArray();
                obj["useRaceValues"] = false;
                obj["aggressiveZoneSize"] = 0;
                obj["aggressiveLevelDiff"] = 0;
                obj["aggressiveImmunityCriterion"] = string.Empty;
                obj["aggressiveAttackDelay"] = 0;

                if (monster.NameId > 0)
                    nameIds.Add(monster.NameId);

                items.Add(new OverlayItem { Id = (uint)monster.Id, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "Monsters", items);

            if (nameIds.Count > 0)
                SendI18nPairs(client, nameIds);
        }

        private static Dictionary<string, object> BuildMonsterGradeOverlay(MonsterGrade grade)
        {
            var obj = new Dictionary<string, object>();
            obj["grade"] = grade.GradeId;
            obj["monsterId"] = grade.MonsterId;
            obj["level"] = grade.Level;
            obj["vitality"] = grade.Vitality;
            obj["paDodge"] = grade.PaDodge;
            obj["pmDodge"] = grade.PmDodge;
            obj["wisdom"] = grade.Wisdom;
            obj["earthResistance"] = grade.EarthResistance;
            obj["airResistance"] = grade.AirResistance;
            obj["fireResistance"] = grade.FireResistance;
            obj["waterResistance"] = grade.WaterResistance;
            obj["neutralResistance"] = grade.NeutralResistance;
            obj["gradeXp"] = grade.GradeXp;
            obj["lifePoints"] = grade.LifePoints;
            obj["actionPoints"] = grade.ActionPoints;
            obj["movementPoints"] = grade.MovementPoints;
            obj["damageReflect"] = 0;
            obj["hiddenLevel"] = grade.HiddenLevel;
            obj["strength"] = grade.Strength;
            obj["intelligence"] = grade.Intelligence;
            obj["chance"] = grade.Chance;
            obj["agility"] = grade.Agility;
            return obj;
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            using (var wait = new ManualResetEvent(false))
            {
                T result = default(T);
                Exception exception = null;

                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                    }
                    finally
                    {
                        wait.Set();
                    }
                });

                wait.WaitOne();

                if (exception != null)
                    ExceptionDispatchInfo.Capture(exception).Throw();

                return result;
            }
        }

        // Send NpcMessages overlay so client can find message objects via overlay instead of d2o files
        public void SendNpcMessageOverlay(WorldClient client, IEnumerable<NpcMessage> messages)
        {
            if (client == null || messages == null)
                return;

            var items = new List<OverlayItem>();
            foreach (var msg in messages)
            {
                if (msg == null)
                    continue;

                var obj = new Dictionary<string, object>();
                obj["id"] = msg.Id;              // Sequential message ID (e.g., 200011)
                obj["messageId"] = msg.MessageId; // i18n text ID (e.g., 783102)
                // Resolve NPC template id for this message. There's no direct NpcId on NpcMessage records,
                // so try to find an associated npcs_actions entry of type 'Talk' where Parameter0 == message.Id
                int resolvedNpcId = 0;
                try
                {
                    var npcIdQuery = WorldServer.Instance.DBAccessor.Database
                        .Query<int>("SELECT NpcId FROM npcs_actions WHERE Type = 'Talk' AND Parameter0 = @0 LIMIT 1", (int)msg.Id)
                        .FirstOrDefault();
                    if (npcIdQuery > 0)
                        resolvedNpcId = npcIdQuery;

                    logger.Debug("ClientOverlay: Resolved NpcId={0} for NpcMessage.Id={1} (messageId={2})", resolvedNpcId, msg.Id, msg.MessageId);
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "ClientOverlay: Failed to resolve NpcId for NpcMessage.Id={0}", msg.Id);
                }
                obj["npcId"] = resolvedNpcId; // NPC template ID for injecting into Npc.dialogMessages (0 if unknown)

                // messageParams: vector of string parameter placeholders
                if (msg.Parameters != null && msg.Parameters.Count > 0)
                {
                    obj["messageParams"] = msg.Parameters.Cast<object>().ToArray();
                }
                else
                {
                    obj["messageParams"] = new object[0]; // Empty array
                }

                // Use MessageId as the overlay item ID so client can find it via getNpcMessageById(messageId)
                items.Add(new OverlayItem { Id = (uint)msg.MessageId, Obj = obj });
            }

            if (items.Count == 0)
                return;

            SendOverlay(client, "NpcMessages", items);
        }

        private void SendOverlay(WorldClient client, string module, List<OverlayItem> items)
        {
            if (items == null || items.Count == 0)
                return;

            // Try to send in chunks to avoid exceeding buffer limits
            var chunks = SplitIntoChunks(items, module);
            var totalChunks = chunks.Count;

            for (int chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
            {
                var chunkItems = chunks[chunkIndex];
                var json = BuildOverlayJson(module, chunkItems);
                var payload = "SOLOFUS_GDATA:" + json;
                var bytes = Encoding.UTF8.GetBytes(payload);

                var ids = chunkItems.Count <= 10
                    ? string.Join(",", chunkItems.Select(i => i.Id.ToString()).ToArray())
                    : string.Format("{0}...({1} items)", chunkItems[0].Id, chunkItems.Count);

                // Debug logging for GDATA overlay sends
                logger.Info("ClientOverlay: Sending GDATA module={0} ids=[{1}] ({2} bytes)", 
                    module, ids, bytes.Length);

                try
                {
                    m_publisher.Publish(client, ClientOverlayPublication.GameData(json));
                }
                catch (Exception ex)
                {
                    logger.Error(ex, "ClientOverlay: Failed to send {0} overlay chunk {1}/{2} ({3} bytes)",
                        module, chunkIndex + 1, totalChunks, bytes.Length);
                    throw;
                }
            }
        }

        private List<List<OverlayItem>> SplitIntoChunks(List<OverlayItem> items, string module)
        {
            var chunks = new List<List<OverlayItem>>();
            var currentChunk = new List<OverlayItem>();
            int currentSize = EstimateBaseJsonSize(module);

            foreach (var item in items)
            {
                // Estimate the size of this item
                var itemSize = EstimateItemJsonSize(item);

                // If adding this item would exceed the limit, start a new chunk
                if (currentChunk.Count > 0 && currentSize + itemSize > MaxChunkSize)
                {
                    chunks.Add(currentChunk);
                    currentChunk = new List<OverlayItem>();
                    currentSize = EstimateBaseJsonSize(module);
                }

                currentChunk.Add(item);
                currentSize += itemSize;
            }

            // Add the last chunk if not empty
            if (currentChunk.Count > 0)
            {
                chunks.Add(currentChunk);
            }

            return chunks;
        }

        private static int EstimateBaseJsonSize(string module)
        {
            // Base JSON: {"module":"XXX","items":[]}
            return 30 + (module?.Length ?? 0) + 20; // SOLOFUS_GDATA: prefix overhead
        }

        private static int EstimateItemJsonSize(OverlayItem item)
        {
            if (item == null || item.Obj == null)
                return 50; // Minimal size

            // Rough estimate: serialize to check size
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\"id\":").Append(item.Id).Append(",\"obj\":");
                AppendObject(sb, item.Obj);
                sb.Append("}");
                // UTF-8 encoding can expand characters, add 20% overhead
                return (int)(sb.Length * 1.2);
            }
            catch
            {
                return 500; // Default estimate on error
            }
        }

        private string ResolveNpcName(int npcId)
        {
            if (npcId <= 0)
                return null;

            try
            {
                var npcTemplate = NpcManager.Instance.GetNpcTemplate(npcId);
                if (npcTemplate != null)
                {
                    var npcName = npcTemplate.Name;
                    if (!string.IsNullOrWhiteSpace(npcName) && !string.Equals(npcName, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                    {
                        return npcName;
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "ClientOverlay: Failed to resolve NPC name for id {0}", npcId);
            }

            return $"PNJ #{npcId}";
        }

        private string ResolveItemName(int itemId)
        {
            if (itemId <= 0)
                return null;

            try
            {
                var itemTemplate = Game.Items.ItemManager.Instance.TryGetTemplate(itemId);
                if (itemTemplate != null)
                {
                    var itemName = itemTemplate.Name;
                    if (!string.IsNullOrWhiteSpace(itemName) && !string.Equals(itemName, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
                    {
                        return itemName;
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "ClientOverlay: Failed to resolve Item name for id {0}", itemId);
            }

            return $"Objet #{itemId}";
        }

        private string ResolveMonsterToken(int monsterId)
        {
            if (monsterId <= 0)
                return null;

            try
            {
                var monsterTemplate = Game.Actors.RolePlay.Monsters.MonsterManager.Instance.GetTemplate(monsterId);
                if (monsterTemplate != null && !string.IsNullOrWhiteSpace(monsterTemplate.Name))
                {
                    return $"{{chatmonster,{monsterId}::[{monsterTemplate.Name}]}}";
                }
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "ClientOverlay: Failed to resolve Monster token for id {0}", monsterId);
            }

            return $"{{chatmonster,{monsterId}}}";
        }

        private string ResolveObjectiveTypeText(int typeId, Dictionary<int, uint> cache)
        {
            var nameId = ResolveObjectiveTypeNameId(typeId, cache);
            if (nameId == 0)
                return null;

            var text = TextManager.Instance.GetText(nameId);
            if (string.IsNullOrEmpty(text) || string.Equals(text, TextManager.MissingTextPlaceholder, StringComparison.Ordinal))
            {
                string fallback;
                if (TryGetFallbackText(nameId, out fallback))
                {
                    text = fallback;
                }
            }

            return text;
        }

        private uint ResolveObjectiveTypeNameId(int typeId, Dictionary<int, uint> cache)
        {
            if (cache != null && cache.TryGetValue(typeId, out var cached))
            {
                return cached;
            }

            uint nameId = 0;
            try
            {
                var queryResult = WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT NameId FROM quests_objectives_types WHERE Id = @id", new { id = typeId })
                    .FirstOrDefault();
                if (queryResult > 0)
                {
                    nameId = (uint)queryResult;
                }
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "ClientOverlay: Failed to read QuestObjectiveType NameId for {0}", typeId);
            }

            if (nameId == 0)
            {
                ObjectiveTypeFallback fallback;
                if (ObjectiveTypeFallbacks.TryGetValue(typeId, out fallback) && fallback != null && fallback.NameId != 0)
                {
                    nameId = fallback.NameId;
                }
            }

            if (cache != null)
            {
                cache[typeId] = nameId;
            }
            return nameId;
        }

        private static string FormatObjectiveText(string template, string[] dialogParams)
        {
            if (string.IsNullOrEmpty(template) || dialogParams == null || dialogParams.Length == 0)
                return template;

            var result = template;
            for (var i = 0; i < dialogParams.Length; i++)
            {
                var placeholder = "#" + (i + 1);
                var replacement = dialogParams[i] ?? string.Empty;
                result = result.Replace(placeholder, replacement);
            }

            return result;
        }

        private double ComputeOverlayKamasReward(WorldClient client, QuestStepTemplate stepTemplate)
        {
            if (client?.Character == null || stepTemplate == null)
                return 0d;

            if (stepTemplate.KamasRatio <= 0d)
                return 0d;

            var characterLevel = Math.Max(1, (int)client.Character.Level);
            var level = stepTemplate.KamasScaleWithPlayerLevel ? characterLevel : stepTemplate.OptimalLevel;
            if (level <= 0)
                level = characterLevel;

            var duration = stepTemplate.Duration > 0d ? stepTemplate.Duration : 1d;
            var baseValue = Math.Pow(level, 2) + 20 * level - 20;
            var raw = Math.Floor(baseValue * stepTemplate.KamasRatio * duration);
            return Math.Max(0d, raw);
        }

        private double ComputeOverlayExperienceReward(WorldClient client, QuestStepTemplate stepTemplate)
        {
            if (client?.Character == null || stepTemplate == null)
                return 0d;

            if (stepTemplate.XpRatio <= 0d)
                return 0d;

            var characterLevel = Math.Max(1, (int)client.Character.Level);
            var optimalLevel = stepTemplate.OptimalLevel > 0 ? stepTemplate.OptimalLevel : characterLevel;
            var duration = stepTemplate.Duration > 0d ? stepTemplate.Duration : 1d;

            if (characterLevel > optimalLevel && optimalLevel > 0)
            {
                var rewardLevel = (int)Math.Min(characterLevel, Math.Max(1, optimalLevel * 0.7));
                var fixedOptimal = GetFixedExperienceReward(optimalLevel, duration, stepTemplate.XpRatio);
                var fixedReward = GetFixedExperienceReward(rewardLevel, duration, stepTemplate.XpRatio);
                var reducedOptimal = (1d - 0.7d) * fixedOptimal;
                var reducedReward = 0.7d * fixedReward;
                var sum = Math.Floor(reducedOptimal + reducedReward);
                return Math.Max(0d, Math.Floor(sum * 2.25d));
            }

            return Math.Max(0d, Math.Floor(GetFixedExperienceReward(characterLevel, duration, stepTemplate.XpRatio)));
        }

        private static double GetFixedExperienceReward(int level, double duration, double xpRatio)
        {
            if (level <= 0 || xpRatio <= 0d)
                return 0d;

            var safeDuration = duration > 0d ? duration : 1d;
            var levelPow = Math.Pow(100 + 2 * level, 2);
            return level * levelPow / 20d * safeDuration * xpRatio;
        }

        private static bool IsLevelInRewardRange(int characterLevel, int minLevel, int maxLevel)
        {
            if (characterLevel <= 0)
                return false;

            var matchesMin = minLevel <= 0 || characterLevel >= minLevel;
            var matchesMax = maxLevel <= 0 || characterLevel <= maxLevel;
            return matchesMin && matchesMax;
        }

        #region JSON builders (minimal, no external deps)

        private static string BuildI18nPairsJson(List<I18nPair> pairs)
        {
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"pairs\":[");
            for (int i = 0; i < pairs.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('{');
                sb.Append("\"id\":").Append(pairs[i].Id);
                sb.Append(',');
                sb.Append("\"text\":\"").Append(EscapeJson(pairs[i].Text)).Append('"');
                sb.Append('}');
            }
            sb.Append(']');
            sb.Append('}');
            return sb.ToString();
        }

        private static string BuildOverlayJson(string module, List<OverlayItem> items)
        {
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"module\":\"").Append(EscapeJson(module)).Append('"');
            sb.Append(',');
            sb.Append("\"items\":[");
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('{');
                sb.Append("\"id\":").Append(items[i].Id);
                sb.Append(',');
                sb.Append("\"obj\":");
                AppendObject(sb, items[i].Obj);
                sb.Append('}');
            }
            sb.Append(']');
            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendObject(StringBuilder sb, Dictionary<string, object> obj)
        {
            sb.Append('{');
            bool first = true;
            foreach (var kv in obj)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(EscapeJson(kv.Key)).Append('"').Append(':');
                AppendValue(sb, kv.Value);
            }
            sb.Append('}');
        }

        private static void AppendArray(StringBuilder sb, IEnumerable<object> arr)
        {
            sb.Append('[');
            bool first = true;
            foreach (var v in arr)
            {
                if (!first) sb.Append(',');
                first = false;
                AppendValue(sb, v);
            }
            sb.Append(']');
        }

        private static void AppendValue(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            var s = value as string;
            if (s != null)
            {
                sb.Append('"').Append(EscapeJson(s)).Append('"');
                return;
            }

            var dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                AppendObject(sb, dict);
                return;
            }

            var objArray = value as object[];
            if (objArray != null)
            {
                AppendArray(sb, objArray);
                return;
            }

            // numbers / booleans
            if (value is bool)
            {
                sb.Append(((bool)value) ? "true" : "false");
                return;
            }

            if (value is int || value is uint || value is short || value is ushort || value is long || value is ulong)
            {
                sb.Append(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                return;
            }

            if (value is float || value is double || value is decimal)
            {
                sb.Append(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                return;
            }

            // fallback string
            sb.Append('"').Append(EscapeJson(value.ToString())).Append('"');
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            s = TextEncodingRepair.NormalizeVisibleText(s);
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                var c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4"));
                        }
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        #endregion

        private struct I18nPair
        {
            public uint Id;
            public string Text;
        }

        /// <summary>
        /// Public overlay item for direct overlay sending from other modules
        /// </summary>
        public sealed class OverlayItem
        {
            [Newtonsoft.Json.JsonProperty("id")]
            public uint Id { get; set; }

            [Newtonsoft.Json.JsonProperty("obj")]
            public Dictionary<string, object> Obj { get; set; }
        }

        /// <summary>
        /// Send overlay data directly from external modules (e.g., BountyQuestBridge)
        /// </summary>
        public void SendOverlayDirect(WorldClient client, string module, List<OverlayItem> items)
        {
            if (client == null || items == null || items.Count == 0)
                return;

            SendOverlay(client, module, items);
        }
    }
}

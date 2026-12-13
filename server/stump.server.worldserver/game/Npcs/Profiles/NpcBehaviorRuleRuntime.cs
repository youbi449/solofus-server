using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Handlers.Chat;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcBehaviorRuleRuntime
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(30);

        private readonly ConcurrentDictionary<int, ConcurrentDictionary<int, DateTime>> m_lastTriggerUtcByCharacter
            = new ConcurrentDictionary<int, ConcurrentDictionary<int, DateTime>>();

        private readonly ConcurrentDictionary<int, ConcurrentDictionary<int, int>> m_executionCountByCharacter
            = new ConcurrentDictionary<int, ConcurrentDictionary<int, int>>();

        private readonly ConcurrentDictionary<int, ConcurrentDictionary<int, byte>> m_visitedMapsByCharacter
            = new ConcurrentDictionary<int, ConcurrentDictionary<int, byte>>();

        public static NpcBehaviorRuleRuntime Instance { get; } = new NpcBehaviorRuleRuntime();

        private NpcBehaviorRuleRuntime()
        {
        }

        public void ExecuteMapEnterRules(Character character)
        {
            if (character == null || character.Map == null)
                return;

            var npcs = character.Map.GetActors<Npc>().ToArray();
            if (npcs.Length == 0)
                return;

            var templateIds = npcs.Select(x => x.TemplateId).Distinct().ToArray();
            var rules = LoadMapEnterRules(templateIds);
            if (rules.Length == 0)
                return;

            var isFirstTimeOnMap = MarkAndCheckFirstVisit(character.Id, character.Map.Id);
            var npcByTemplateId = npcs
                .GroupBy(x => x.TemplateId)
                .ToDictionary(g => g.Key, g => g.OrderBy(n => n.Id).First());

            foreach (var rule in rules.OrderBy(x => x.SortOrder).ThenBy(x => x.Id))
            {
                if (!npcByTemplateId.TryGetValue(rule.NpcTemplateId, out var npc))
                    continue;

                if (!EvaluateCondition(rule, character, isFirstTimeOnMap))
                    continue;

                if (IsInCooldown(character.Id, rule.Id, rule.IntervalSeconds))
                    continue;

                if (HasReachedExecutionLimit(character.Id, rule.Id, rule.MaxExecutions))
                    continue;

                var message = ResolveMessage(rule);
                if (string.IsNullOrWhiteSpace(message))
                    continue;

                ChatHandler.SendChatServerMessage(
                    character.Map.Clients,
                    ChatActivableChannelsEnum.CHANNEL_GLOBAL,
                    message,
                    DateTime.Now.GetUnixTimeStamp(),
                    string.Empty,
                    npc.Id,
                    npc.Template?.Name ?? "NPC",
                    0);

                RegisterExecution(character.Id, rule.Id);
            }
        }

        private static NpcBehaviorRuleRecord[] LoadMapEnterRules(int[] templateIds)
        {
            if (templateIds == null || templateIds.Length == 0)
                return Array.Empty<NpcBehaviorRuleRecord>();

            try
            {
                var placeholders = string.Join(",", templateIds.Select((_, i) => "@" + i));
                var sql = "SELECT * FROM npc_behavior_rules WHERE IsEnabled = 1 AND LOWER(TriggerType) = 'mapenter' " +
                          "AND LOWER(ActionType) = 'say' AND NpcTemplateId IN (" + placeholders + ")";

                var args = templateIds.Cast<object>().ToArray();
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Query<NpcBehaviorRuleRecord>(sql, args).ToArray());
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[NpcBehaviorRuleRuntime] Failed to load mapEnter rules for templates [{0}]", string.Join(",", templateIds));
                return Array.Empty<NpcBehaviorRuleRecord>();
            }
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

        private static bool EvaluateCondition(NpcBehaviorRuleRecord rule, Character character, bool isFirstTimeOnMap)
        {
            var condition = (rule.ConditionType ?? "always").Trim().ToLowerInvariant();
            switch (condition)
            {
                case "always":
                    return true;

                case "firsttimeonmap":
                    return isFirstTimeOnMap;

                case "questactive":
                    return rule.QuestId.HasValue && character.Quests.Any(q =>
                        q.Template != null &&
                        q.Template.Id == rule.QuestId.Value &&
                        !q.Finished);

                case "questcompleted":
                    return rule.QuestId.HasValue && character.Quests.Any(q =>
                        q.Template != null &&
                        q.Template.Id == rule.QuestId.Value &&
                        q.Finished);

                default:
                    return false;
            }
        }

        private bool IsInCooldown(int characterId, int ruleId, int? configuredIntervalSeconds)
        {
            var interval = configuredIntervalSeconds.HasValue && configuredIntervalSeconds.Value > 0
                ? TimeSpan.FromSeconds(configuredIntervalSeconds.Value)
                : DefaultCooldown;

            var byRule = m_lastTriggerUtcByCharacter.GetOrAdd(characterId, _ => new ConcurrentDictionary<int, DateTime>());
            var now = DateTime.UtcNow;

            if (byRule.TryGetValue(ruleId, out var lastAt) && now - lastAt < interval)
                return true;

            byRule[ruleId] = now;
            return false;
        }

        private bool MarkAndCheckFirstVisit(int characterId, int mapId)
        {
            var visitedMaps = m_visitedMapsByCharacter.GetOrAdd(characterId, _ => new ConcurrentDictionary<int, byte>());
            return visitedMaps.TryAdd(mapId, 0);
        }

        private bool HasReachedExecutionLimit(int characterId, int ruleId, int? maxExecutions)
        {
            if (!maxExecutions.HasValue || maxExecutions.Value <= 0)
                return false;

            var byRule = m_executionCountByCharacter.GetOrAdd(characterId, _ => new ConcurrentDictionary<int, int>());
            if (!byRule.TryGetValue(ruleId, out var currentCount))
                return false;

            return currentCount >= maxExecutions.Value;
        }

        private void RegisterExecution(int characterId, int ruleId)
        {
            var byRule = m_executionCountByCharacter.GetOrAdd(characterId, _ => new ConcurrentDictionary<int, int>());
            byRule.AddOrUpdate(ruleId, 1, (_, current) => current + 1);
        }

        private static string ResolveMessage(NpcBehaviorRuleRecord rule)
        {
            if (string.IsNullOrWhiteSpace(rule.ActionPayload))
                return null;

            try
            {
                var payload = JObject.Parse(rule.ActionPayload);
                var messageText = payload.Value<string>("messageText");
                if (!string.IsNullOrWhiteSpace(messageText))
                    return messageText;

                var messageLangId = payload.Value<int?>("messageLangId");
                if (!messageLangId.HasValue || messageLangId.Value <= 0)
                    return null;

                var resolved = TextManager.Instance.GetText((uint)messageLangId.Value);
                if (string.IsNullOrWhiteSpace(resolved) || resolved == TextManager.MissingTextPlaceholder)
                    return null;

                return resolved;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[NpcBehaviorRuleRuntime] Invalid ActionPayload JSON for ruleId={0}", rule.Id);
                return null;
            }
        }
    }
}

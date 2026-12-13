using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Quests;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcDialogOverlayComposer
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly NpcProfileCache m_cache;

        public NpcDialogOverlayComposer(NpcProfileCache cache)
        {
            m_cache = cache;
        }

        public NpcDialogOverlayPacket Compose(Character character, Npc npc, string explicitSceneKey = null)
        {
            if (npc == null)
                return null;

            // BOUNTY BOARD: Dynamic dialog generation (bypasses profile system)
            if (BountyBoardDialogBuilder.IsBountyBoard(npc))
            {
                Logger.Debug("[NpcDialogOverlayComposer] Bounty board detected for npc template {0}", npc.Template.Id);
                return BountyBoardDialogBuilder.BuildDialog(character, npc);
            }

            var profile = m_cache.Get(npc.Template.Id);
            if (profile == null)
            {
                Logger.Debug("[NpcDialogOverlayComposer] No overlay profile for npc template {0}", npc.Template.Id);
                return null;
            }

            if (string.IsNullOrEmpty(explicitSceneKey)
                && BlopDungeonFlow.TryGetAutomaticSceneKey(npc.Template.Id, character?.Map?.Id ?? 0, out var blopSceneKey))
            {
                var automaticScene = ResolveExplicitScene(profile, character, blopSceneKey);
                if (automaticScene != null)
                    return NpcDialogOverlayPacket.FromScene(
                        profile,
                        automaticScene.Scene,
                        automaticScene.QuestState,
                        automaticScene.MatchedConditions,
                        GetDialogParameters(profile, automaticScene.Scene, character));
            }

            var selection = ResolveScene(profile, character, explicitSceneKey);
            NpcDialogScene scene = null;
            if (selection == null || selection.Scene == null)
            {
                Logger.Warn("[NpcDialogOverlayComposer] No scene resolved for npc template {0} (sceneKey={1})", npc.Template.Id, explicitSceneKey ?? "<default>");
                scene = CreateFallbackScene(profile, npc);
                if (scene == null)
                    return null;

                return NpcDialogOverlayPacket.FromScene(
                    profile,
                    scene,
                    ToQuestStateString(scene, null),
                    new List<NpcDialogScene.NpcDialogCondition>(0),
                    GetDialogParameters(profile, scene, character));
            }

            return NpcDialogOverlayPacket.FromScene(
                profile,
                selection.Scene,
                selection.QuestState,
                selection.MatchedConditions,
                GetDialogParameters(profile, selection.Scene, character));
        }

        private static IReadOnlyList<string> GetDialogParameters(
            NpcDialogProfile profile,
            NpcDialogScene scene,
            Character character)
        {
            if (profile?.Profile == null || scene == null)
                return scene?.Parameters;

            if (!string.Equals(profile.Profile.Kind, "banker", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(scene.SceneKey, "bank:default", StringComparison.OrdinalIgnoreCase))
            {
                return scene.Parameters;
            }

            var accessPrice = character?.Bank?.GetAccessPrice() ?? 0;
            return new[] { accessPrice.ToString() };
        }

        private static SceneSelection ResolveScene(NpcDialogProfile profile, Character character, string explicitSceneKey)
        {
            var explicitScene = ResolveExplicitScene(profile, character, explicitSceneKey);
            if (explicitScene != null)
                return explicitScene;

            var questScene = ResolveQuestScene(profile, character);
            if (questScene != null)
                return questScene;

            var defaultScene = profile.GetDefaultScene();
            if (defaultScene != null && defaultScene.IsEnabled && AreSceneConditionsSatisfied(defaultScene, character))
                return BuildSelection(defaultScene, character, null);

            var defaultStageScene = profile.Scenes
                .Where(s => s != null && s.IsEnabled && !s.IsQuestScene
                    && s.Stage == NpcDialogScene.OverlayQuestStage.Default
                    && AreSceneConditionsSatisfied(s, character))
                .OrderByDescending(s => s.PriorityApplied)
                .ThenBy(s => s.SceneKey, StringComparer.Ordinal)
                .FirstOrDefault();

            if (defaultStageScene != null)
                return BuildSelection(defaultStageScene, character, null);

            var enabledScenes = profile.Scenes
                .Where(s => s != null && s.IsEnabled && !s.IsQuestScene && AreSceneConditionsSatisfied(s, character))
                .OrderByDescending(s => s.PriorityApplied)
                .ThenBy(s => s.SceneKey, StringComparer.Ordinal)
                .FirstOrDefault();

            return enabledScenes != null
                ? BuildSelection(enabledScenes, character, null)
                : null;
        }

        private static SceneSelection ResolveExplicitScene(NpcDialogProfile profile, Character character, string explicitSceneKey)
        {
            if (!string.IsNullOrEmpty(explicitSceneKey) && profile.TryGetScene(explicitSceneKey, out var requested))
            {
                if (requested != null && requested.IsEnabled && AreSceneConditionsSatisfied(requested, character))
                {
                    QuestStage? hint = null;
                    if (requested.IsQuestScene && character != null && requested.QuestId.HasValue)
                    {
                        hint = DetermineQuestStage(character, requested.QuestId.Value);
                    }

                    return BuildSelection(requested, character, hint);
                }

                Logger.Debug("[NpcDialogOverlayComposer] Explicit scene '{0}' ignored (disabled or conditions not met).", explicitSceneKey);
            }

            return null;
        }

        private static SceneSelection ResolveQuestScene(NpcDialogProfile profile, Character character)
        {
            if (character == null)
                return null;

            var enabledScenes = profile.Scenes
                .Where(s => s != null && s.IsEnabled)
                .ToList();

            if (enabledScenes.Count == 0)
                return null;

            var candidates = BuildQuestCandidates(enabledScenes, character);
            if (candidates.Count == 0)
                return null;

            var selected = candidates
                .OrderByDescending(c => c.PriorityScore)
                .ThenByDescending(c => c.MatchQuality)
                .ThenByDescending(c => c.Scene.PriorityApplied)
                .ThenBy(c => c.Scene.QuestId ?? int.MaxValue)
                .ThenBy(c => c.Scene.SceneKey, StringComparer.Ordinal)
                .First();

            return BuildSelection(selected.Scene, character, selected.PlayerStage);
        }

        private static List<SceneCandidate> BuildQuestCandidates(IEnumerable<NpcDialogScene> scenes, Character character)
        {
            var results = new List<SceneCandidate>();

            foreach (var scene in scenes)
            {
                if (scene == null || !scene.IsQuestScene)
                    continue;

                var candidate = CreateCandidate(scene, character);
                if (candidate != null)
                    results.Add(candidate);
            }

            return results;
        }

        private static SceneCandidate CreateCandidate(NpcDialogScene scene, Character character)
        {
            if (!scene.QuestId.HasValue)
                return null;

            var questStage = DetermineQuestStage(character, scene.QuestId.Value);

            // Check scene conditions
            if (scene.Conditions != null && scene.Conditions.Count > 0)
            {
                foreach (var condition in scene.Conditions)
                {
                    if (!IsConditionSatisfied(condition, character, scene, questStage))
                        return null;
                }
            }

            // Check start criteria if we are at Start stage
            if (questStage == QuestStage.Start)
            {
                var questTemplate = QuestManager.Instance.GetQuestTemplate(scene.QuestId.Value);
                if (questTemplate != null)
                {
                    // Check LevelMin
                    if (character.Level < questTemplate.LevelMin)
                        return null;

                    // Check LevelMax
                    if (questTemplate.LevelMax > 0 && character.Level > questTemplate.LevelMax)
                        return null;

                    // Check StartCriterion
                    if (questTemplate.StartCriterion != null && !questTemplate.StartCriterion.Eval(character))
                        return null;
                }
            }

            var matchResult = EvaluateQuestStageMatch(questStage, scene.Stage);
            if (!matchResult.HasValue)
                return null;

            var penalty = matchResult.Value.Penalty;
            var priorityScore = scene.PriorityApplied - penalty;

            return new SceneCandidate
            {
                Scene = scene,
                PriorityScore = priorityScore,
                MatchQuality = matchResult.Value.Quality,
                PlayerStage = questStage
            };
        }

        private static SceneSelection BuildSelection(NpcDialogScene scene, Character character, QuestStage? resolvedStageHint)
        {
            if (scene == null)
                return null;

            QuestStage? resolvedStage = resolvedStageHint;

            if (!resolvedStage.HasValue && scene.IsQuestScene && scene.QuestId.HasValue && character != null)
            {
                resolvedStage = DetermineQuestStage(character, scene.QuestId.Value);
            }
            else if (!resolvedStage.HasValue && TryMapToQuestStage(scene.Stage, out var mappedStage))
            {
                resolvedStage = mappedStage;
            }

            var questState = ToQuestStateString(scene, resolvedStage);
            var matchedConditions = EvaluateMatchedConditions(character, scene, resolvedStage);

            return new SceneSelection
            {
                Scene = scene,
                QuestState = questState,
                MatchedConditions = matchedConditions,
                ResolvedStage = resolvedStage
            };
        }

        private static IReadOnlyList<NpcDialogScene.NpcDialogCondition> EvaluateMatchedConditions(
            Character character,
            NpcDialogScene scene,
            QuestStage? resolvedStage)
        {
            if (scene == null || scene.Conditions == null || scene.Conditions.Count == 0)
                return new List<NpcDialogScene.NpcDialogCondition>(0);

            var matches = new List<NpcDialogScene.NpcDialogCondition>();

            foreach (var condition in scene.Conditions)
            {
                if (IsConditionSatisfied(condition, character, scene, resolvedStage))
                {
                    matches.Add(condition);
                }
            }

            return matches;
        }

        private static bool IsConditionSatisfied(
            NpcDialogScene.NpcDialogCondition condition,
            Character character,
            NpcDialogScene scene,
            QuestStage? resolvedStage)
        {
            if (condition == null || string.IsNullOrWhiteSpace(condition.Type))
                return false;

            var type = condition.Type.Trim().ToLowerInvariant();
            var questState = ToQuestStateString(scene, resolvedStage);

            switch (type)
            {
                case "alignment":
                    {
                        var expected = ExtractInt(condition.Value);
                        return expected.HasValue && character != null && (int)character.AlignmentSide == expected.Value;
                    }
                case "queststage":
                case "queststate":
                    {
                        var expected = condition.Value != null ? condition.Value.ToString() : null;
                        if (string.IsNullOrWhiteSpace(expected))
                            return false;
                        return string.Equals(questState, expected.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase);
                    }
                case "questcompleted":
                    {
                        var questId = ExtractInt(condition.Value);
                        if (!questId.HasValue || character == null)
                            return false;

                        var quest = character.Quests?.FirstOrDefault(q => q.Template != null && q.Template.Id == questId.Value);
                        return quest != null && quest.Finished;
                    }
                case "questactive":
                    {
                        var questId = ExtractInt(condition.Value);
                        if (!questId.HasValue || character == null)
                            return false;

                        var quest = character.Quests?.FirstOrDefault(q => q.Template != null && q.Template.Id == questId.Value);
                        return quest != null && !quest.Finished;
                    }
                case "queststepcomplete":
                    {
                        if (!resolvedStage.HasValue)
                            return false;

                        var questId = ExtractInt(condition.Value);
                        if (questId.HasValue && character != null)
                        {
                            var quest = character.Quests?.FirstOrDefault(q => q.Template != null && q.Template.Id == questId.Value);
                            if (quest != null && quest.Finished)
                                return true;
                        }

                        return resolvedStage.Value == QuestStage.TurnIn || resolvedStage.Value == QuestStage.Post;
                    }
                default:
                    return false;
            }
        }

        private static bool AreSceneConditionsSatisfied(NpcDialogScene scene, Character character)
        {
            if (scene == null || scene.Conditions == null || scene.Conditions.Count == 0)
                return true;

            // Non-quest scenes historically ignore quest conditions. Keep that behavior
            // and only evaluate the alignment condition used by the militiamen dialogs.
            foreach (var condition in scene.Conditions)
            {
                if (condition == null || !string.Equals(condition.Type?.Trim(), "alignment", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!IsConditionSatisfied(condition, character, scene, null))
                    return false;
            }

            return true;
        }

        private static int? ExtractInt(JToken token)
        {
            if (token == null)
                return null;

            if (token.Type == JTokenType.Integer)
                return token.Value<int>();

            if (token.Type == JTokenType.Float)
                return (int)token.Value<double>();

            if (token.Type == JTokenType.String)
            {
                if (int.TryParse(token.Value<string>(), out var parsed))
                    return parsed;
            }

            if (token.Type == JTokenType.Object)
            {
                var questIdToken = token["questId"];
                if (questIdToken != null)
                {
                    var nested = ExtractInt(questIdToken);
                    if (nested.HasValue)
                        return nested;
                }

                var valueToken = token["value"];
                if (valueToken != null && !ReferenceEquals(valueToken, token))
                {
                    var nestedValue = ExtractInt(valueToken);
                    if (nestedValue.HasValue)
                        return nestedValue;
                }
            }

            return null;
        }

        private static string ToQuestStateString(NpcDialogScene scene, QuestStage? resolvedStage)
        {
            if (resolvedStage.HasValue)
                return QuestStageToString(resolvedStage.Value);

            var fromScene = OverlayStageToString(scene.Stage);
            if (!string.IsNullOrEmpty(fromScene))
                return fromScene;

            return "default";
        }

        private static string QuestStageToString(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Start:
                    return "start";
                case QuestStage.Progress:
                    return "progress";
                case QuestStage.TurnIn:
                    return "turnIn";
                case QuestStage.Post:
                    return "post";
                default:
                    return "default";
            }
        }

        private static string OverlayStageToString(NpcDialogScene.OverlayQuestStage stage)
        {
            switch (stage)
            {
                case NpcDialogScene.OverlayQuestStage.Start:
                    return "start";
                case NpcDialogScene.OverlayQuestStage.Progress:
                    return "progress";
                case NpcDialogScene.OverlayQuestStage.TurnIn:
                    return "turnIn";
                case NpcDialogScene.OverlayQuestStage.Post:
                    return "post";
                case NpcDialogScene.OverlayQuestStage.Default:
                    return "default";
                case NpcDialogScene.OverlayQuestStage.Custom:
                    return "custom";
                default:
                    return "default";
            }
        }

        private static QuestStage DetermineQuestStage(Character character, int questId)
        {
            if (character == null)
                return QuestStage.Start;

            var quest = character.Quests?.FirstOrDefault(q => q.Template?.Id == questId);
            if (quest == null)
                return QuestStage.Start;

            if (quest.Finished)
                return QuestStage.Post;

            var objectives = quest.CurrentStep?.Objectives;
            // Use IsSatisfied() to include objectives that are ready (e.g. items needed) but not yet validated
            if (objectives != null && objectives.Count > 0 && objectives.All(o => o.IsSatisfied()))
                return QuestStage.TurnIn;

            return QuestStage.Progress;
        }

        private static (int Quality, int Penalty)? EvaluateQuestStageMatch(QuestStage playerStage, NpcDialogScene.OverlayQuestStage sceneStage)
        {
            if (!TryMapToQuestStage(sceneStage, out var definedStage))
                return null;

            // SOLOFUS: Post scenes should NEVER be auto-selected.
            // When a quest is finished, the NPC should show its default/greeting scene, 
            // not the "quest completed" scene indefinitely. Post scenes are only appropriate
            // when explicitly requested (e.g., right after turning in the quest).
            if (playerStage == QuestStage.Post || definedStage == QuestStage.Post)
                return null;

            // Match exact (même stage) = priorité maximale
            if (playerStage == definedStage)
                return (3, 0);

            // Fallbacks autorisés pour les quêtes EN COURS uniquement
            if (playerStage == QuestStage.TurnIn && definedStage == QuestStage.Progress)
                return (2, 5);

            if (playerStage == QuestStage.TurnIn && definedStage == QuestStage.Start)
                return (1, 10);

            if (playerStage == QuestStage.Progress && definedStage == QuestStage.Start)
                return (2, 5);

            return null;
        }

        private static bool TryMapToQuestStage(NpcDialogScene.OverlayQuestStage stage, out QuestStage mapped)
        {
            switch (stage)
            {
                case NpcDialogScene.OverlayQuestStage.Start:
                    mapped = QuestStage.Start;
                    return true;
                case NpcDialogScene.OverlayQuestStage.Progress:
                    mapped = QuestStage.Progress;
                    return true;
                case NpcDialogScene.OverlayQuestStage.TurnIn:
                    mapped = QuestStage.TurnIn;
                    return true;
                case NpcDialogScene.OverlayQuestStage.Post:
                    mapped = QuestStage.Post;
                    return true;
                default:
                    mapped = QuestStage.Start;
                    return false;
            }
        }

        private static NpcDialogScene CreateFallbackScene(NpcDialogProfile profile, Npc npc)
        {
            if (profile?.Profile == null)
                return null;

            var parameters = new List<string>();
            var npcName = npc?.Template?.Name;
            if (!string.IsNullOrWhiteSpace(npcName))
            {
                parameters.Add(npcName);
            }

            return new NpcDialogScene(
                -profile.Profile.TemplateId,
                profile.Profile.TemplateId,
                "fallback",
                profile.Profile.NameLangId,
                parameters,
                new List<NpcDialogReply>(),
                null,
                0,
                null,
                null,
                true);
        }

        private enum QuestStage
        {
            Start,
            Progress,
            TurnIn,
            Post
        }

        private sealed class SceneCandidate
        {
            public NpcDialogScene Scene { get; set; }

            public int PriorityScore { get; set; }

            public int MatchQuality { get; set; }

            public QuestStage PlayerStage { get; set; }
        }

        private sealed class SceneSelection
        {
            public NpcDialogScene Scene { get; set; }

            public string QuestState { get; set; }

            public IReadOnlyList<NpcDialogScene.NpcDialogCondition> MatchedConditions { get; set; }

            public QuestStage? ResolvedStage { get; set; }
        }
    }
}

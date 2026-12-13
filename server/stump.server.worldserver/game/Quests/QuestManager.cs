using System.Collections.Generic;
using System.Linq;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Quests;
using System;

namespace Stump.Server.WorldServer.Game.Quests
{
    public class QuestManager : DataManager<QuestManager>
    {
        private Dictionary<int, QuestTemplate> m_quests;
        private Dictionary<int, QuestStepTemplate> m_questsSteps;
        private Dictionary<int, QuestRewardTemplate> m_questsRewards;
        private Dictionary<int, QuestObjectiveTemplate> m_questsObjectives;

        [Initialization(InitializationPass.Tenth)]
        public override void Initialize()
        {
            m_quests = Database.Query<QuestTemplate>(QuestTemplateRelator.FecthQuery).ToDictionary(x => x.Id);
            m_questsSteps = Database.Query<QuestStepTemplate>(QuestStepRelator.FetchQuery).ToDictionary(x => x.Id);
            m_questsRewards = Database.Query<QuestRewardTemplate>(QuestRewardRelator.FetchQuery).ToDictionary(x => x.Id);
            m_questsObjectives = Database.Query<QuestObjectiveTemplate>(QuestObjectiveRelator.FetchQuery).ToDictionary(x => x.Id);
            foreach (var quest in m_quests.Values)
            {
                if (quest.StepIds == null)
                {
                    quest.Steps = Array.Empty<QuestStepTemplate>();
                    continue;
                }

                quest.Steps = quest.StepIds
                    .Where(id => m_questsSteps.ContainsKey(id))
                    .Select(id => m_questsSteps[id])
                    .ToArray();
            }

            foreach (var step in m_questsSteps.Values)
            {
                // Objectives
                if (step.ObjectiveIds != null && step.ObjectiveIds.Length > 0)
                    step.Objectives = step.ObjectiveIds
                        .Where(id => m_questsObjectives.ContainsKey(id))
                        .Select(id => m_questsObjectives[id])
                        .ToArray();
                else
                    step.Objectives = Array.Empty<QuestObjectiveTemplate>();

                // Rewards
                if (step.RewardsIds != null && step.RewardsIds.Length > 0)
                    step.Rewards = step.RewardsIds
                        .Where(id => m_questsRewards.ContainsKey(id))
                        .Select(id => m_questsRewards[id])
                        .ToArray();
                else
                    step.Rewards = Array.Empty<QuestRewardTemplate>();
            }

            foreach (var objective in m_questsObjectives.Values)
            {
                objective.ObjectivesToTrigger = m_questsObjectives.Values
                    .Where(x => x.TriggeredByObjectiveId == objective.Id)
                    .ToArray();
            }
        }

        public QuestTemplate GetQuestTemplate(int id)
        {
            QuestTemplate template;
            return m_quests.TryGetValue(id, out template) ? template : null;
        }

        public QuestTemplate GetQuestTemplateWithStepId(int id)
        {
            return m_quests.Values.FirstOrDefault(x => x.StepIds.Contains(id));
        }

        public QuestStepTemplate GetQuestStep(int id)
        {
            return m_questsSteps.TryGetValue(id, out QuestStepTemplate template) ? template : null;
        }

        public QuestStepTemplate TryGetQuestStep(int id)
        {
            return m_questsSteps.Values.FirstOrDefault(x => x.Id == id);
        }

        public QuestObjectiveTemplate GetObjectiveTemplate(int id)
        {
            return m_questsObjectives.TryGetValue(id, out QuestObjectiveTemplate template) ? template : null;
        }

        public List<QuestObjectiveStatus> GetStatusByOwnerId(int ownerId)
        {
            return Database.Query<QuestObjectiveStatus>(string.Format(QuestRecordRelator.FetchObjectiveByOwner, ownerId)).ToList();
        }

        /// <summary>
        /// Reload a specific quest template from database without server restart
        /// Feature: 001-quest-editor-enhancement (T039 - US1)
        /// </summary>
        /// <param name="questId">Quest ID to reload</param>
        /// <returns>True if reload succeeded, false otherwise</returns>
        public bool ReloadQuestTemplate(int questId)
        {
            try
            {
                // 1. Fetch quest template from database
                var questQuery = $"SELECT * FROM quests WHERE Id = {questId}";
                var questTemplate = Database.Query<QuestTemplate>(questQuery).FirstOrDefault();

                if (questTemplate == null)
                {
                    Console.WriteLine($"[QuestManager] Quest {questId} not found in database");
                    return false;
                }

                // 2. Fetch related steps
                if (questTemplate.StepIds != null && questTemplate.StepIds.Length > 0)
                {
                    var stepIds = string.Join(",", questTemplate.StepIds);
                    var stepsQuery = $"SELECT * FROM quests_steps WHERE Id IN ({stepIds})";
                    var steps = Database.Query<QuestStepTemplate>(stepsQuery).ToArray();

                    // Update steps dictionary
                    foreach (var step in steps)
                    {
                        if (m_questsSteps.ContainsKey(step.Id))
                            m_questsSteps[step.Id] = step;
                        else
                            m_questsSteps.Add(step.Id, step);

                        // 3. Fetch objectives for this step
                        if (step.ObjectiveIds != null && step.ObjectiveIds.Length > 0)
                        {
                            var objIds = string.Join(",", step.ObjectiveIds);
                            var objQuery = $"SELECT * FROM quests_objectives WHERE Id IN ({objIds})";
                            var objectives = Database.Query<QuestObjectiveTemplate>(objQuery).ToArray();

                            // Update objectives dictionary
                            foreach (var obj in objectives)
                            {
                                if (m_questsObjectives.ContainsKey(obj.Id))
                                    m_questsObjectives[obj.Id] = obj;
                                else
                                    m_questsObjectives.Add(obj.Id, obj);
                            }

                            step.Objectives = objectives;
                        }
                        else
                        {
                            step.Objectives = Array.Empty<QuestObjectiveTemplate>();
                        }

                        // 4. Fetch rewards for this step
                        if (step.RewardsIds != null && step.RewardsIds.Length > 0)
                        {
                            var rewIds = string.Join(",", step.RewardsIds);
                            var rewQuery = $"SELECT * FROM quests_rewards WHERE Id IN ({rewIds})";
                            var rewards = Database.Query<QuestRewardTemplate>(rewQuery).ToArray();

                            // Update rewards dictionary
                            foreach (var reward in rewards)
                            {
                                if (m_questsRewards.ContainsKey(reward.Id))
                                    m_questsRewards[reward.Id] = reward;
                                else
                                    m_questsRewards.Add(reward.Id, reward);
                            }

                            step.Rewards = rewards;
                        }
                        else
                        {
                            step.Rewards = Array.Empty<QuestRewardTemplate>();
                        }
                    }

                    questTemplate.Steps = steps;
                }
                else
                {
                    questTemplate.Steps = Array.Empty<QuestStepTemplate>();
                }

                // 5. Update quest in dictionary
                if (m_quests.ContainsKey(questId))
                    m_quests[questId] = questTemplate;
                else
                    m_quests.Add(questId, questTemplate);

                // 6. Rebuild objective triggers
                foreach (var objective in m_questsObjectives.Values)
                {
                    objective.ObjectivesToTrigger = m_questsObjectives.Values
                        .Where(x => x.TriggeredByObjectiveId == objective.Id)
                        .ToArray();
                }

                Console.WriteLine($"[QuestManager] Successfully reloaded quest template {questId}");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[QuestManager] Error reloading quest {questId}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Reload multiple quest templates at once
        /// </summary>
        /// <param name="questIds">Quest IDs to reload</param>
        /// <returns>Dictionary with questId -> success status</returns>
        public Dictionary<int, bool> ReloadQuestTemplates(params int[] questIds)
        {
            var results = new Dictionary<int, bool>();

            foreach (var questId in questIds)
            {
                results[questId] = ReloadQuestTemplate(questId);
            }

            return results;
        }

        /// <summary>
        /// Get all loaded quest templates (for debugging/admin)
        /// </summary>
        public IEnumerable<QuestTemplate> GetAllQuestTemplates()
        {
            return m_quests.Values;
        }

        /// <summary>
        /// Check if a quest template is loaded
        /// </summary>
        public bool IsQuestLoaded(int questId)
        {
            return m_quests.ContainsKey(questId);
        }
    }
}
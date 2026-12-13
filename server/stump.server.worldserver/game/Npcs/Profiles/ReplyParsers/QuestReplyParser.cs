using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "quest" action type for quest-related NPC interactions
    /// ActionJson format: {"type":"quest", "questId":X, "action|effect":"start|complete"}
    /// Starts or completes quest objectives
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class QuestReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "quest", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[QuestReplyParser] Null parameter(s): character={0}, dialog={1}, actionJson={2}",
                    character != null, dialog != null, actionJson != null);
                return;
            }

            try
            {
                var questIdToken = actionJson["questId"];
                var actionToken = actionJson["action"] ?? actionJson["effect"];

                if (questIdToken == null || actionToken == null)
                {
                    Logger.Error("[QuestReplyParser] Missing required parameters for character {0}", character.Id);
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(questIdToken.ToString(), out var questId) || questId <= 0)
                {
                    Logger.Error("[QuestReplyParser] Invalid questId '{0}' for character {1}", questIdToken, character.Id);
                    dialog.Close();
                    return;
                }

                var action = actionToken.ToString().ToLowerInvariant();

                if (action == "start")
                {
                    // Start quest
                    var quest = Game.Quests.QuestManager.Instance.GetQuestTemplate(questId);
                    if (quest == null)
                    {
                        Logger.Error("[QuestReplyParser] Quest {0} not found", questId);
                        dialog.Close();
                        return;
                    }

                    // Get first step ID from quest
                    var firstStepId = quest.StepIds.FirstOrDefault();
                    if (firstStepId == 0)
                    {
                        Logger.Error("[QuestReplyParser] Quest {0} has no steps", questId);
                        dialog.Close();
                        return;
                    }

                    character.StartQuest(firstStepId);
                    Logger.Info("[QuestReplyParser] Character {0} started quest {1} (step {2})", character.Id, questId, firstStepId);

                    // Refresh dialog instead of closing it to allow smooth transition to the next quest scene
                    dialog.ChangeScene(null);
                }
                else if (action == "complete")
                {
                    // Complete quest by validating any remaining objectives on current step.
                    Logger.Info("[QuestReplyParser] Character {0} attempting to COMPLETE quest {1}", character.Id, questId);

                    var questInstance = character.Quests.FirstOrDefault(q => q.Id == questId && !q.Finished);
                    if (questInstance == null)
                    {
                        Logger.Warn("[QuestReplyParser] Quest {0} not found among active quests for character {1}", questId, character.Id);
                        dialog.Close();
                        return;
                    }

                    if (questInstance.CurrentStep == null)
                    {
                        Logger.Warn("[QuestReplyParser] Quest {0} has null CurrentStep for character {1}", questId, character.Id);
                        dialog.Close();
                        return;
                    }

                    // Vérifier si la quête attend un turn-in (tous objectifs remplis, RequireTurnIn actif)
                    if (questInstance.CurrentStep.WaitingForTurnIn)
                    {
                        var npcId = dialog.Npc?.Template?.Id ?? 0;
                        if (questInstance.CurrentStep.TryTurnIn(npcId))
                        {
                            Logger.Info("[QuestReplyParser] Character {0} turned in quest {1} via NPC {2}", character.Id, questId, npcId);
                        }
                        else
                        {
                            Logger.Warn("[QuestReplyParser] Character {0} failed to turn in quest {1} (wrong NPC or not ready)", character.Id, questId);
                        }

                        // After turn-in, refresh to show greeting/post scene
                        dialog.ChangeScene(null);
                        return;
                    }

                    var pending = questInstance.CurrentStep.Objectives?.Where(o => o != null && !o.Finished).ToArray() ?? Array.Empty<Stump.Server.WorldServer.Game.Quests.QuestObjective>();
                    foreach (var obj in pending)
                    {
                        try
                        {
                            obj.CompleteObjective();
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(ex, "[QuestReplyParser] Failed to complete objective {0} in quest {1} for character {2}", obj?.Template?.Id, questId, character.Id);
                        }
                    }

                    // If no pending objectives were found (already completed), ensure quest progression is applied.
                    if (pending.Length == 0)
                    {
                        try
                        {
                            // If this is the last step, finishing will grant rewards (OnFinished), else it will advance the quest.
                            questInstance.CurrentStep.FinishQuest();
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(ex, "[QuestReplyParser] Failed to finish current step for quest {0} (character {1})", questId, character.Id);
                        }
                    }

                    // Refresh dialog to show the next step or completion scene
                    dialog.ChangeScene(null);
                }
                else
                {
                    Logger.Error("[QuestReplyParser] Unknown action '{0}' for character {1}", action, character.Id);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("[QuestReplyParser] Exception for character {0}: {1}", character.Id, ex);
                dialog.Close();
            }
        }
    }
}

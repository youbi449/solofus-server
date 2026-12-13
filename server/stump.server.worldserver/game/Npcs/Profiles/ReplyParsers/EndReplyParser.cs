using System;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parser for "end" action type
    /// Feature: 001-npc-overlay-migration
    /// Action: Closes NPC dialog gracefully
    /// </summary>
    public class EndReplyParser : IReplyParser
    {
        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Validates if this parser can handle the given ActionJson
        /// </summary>
        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return type == "end";
        }

        /// <summary>
        /// Executes the "end" action: closes the dialog
        /// </summary>
        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null)
            {
                logger.Error("[EndReplyParser] Character is null");
                return;
            }

            if (dialog == null)
            {
                ReplyParserLogger.LogError("end", character, null, "Dialog is null");
                return;
            }

            try
            {
                // SOLOFUS: if current overlay scene indicates a quest post scene ("quest:{id}:post"),
                // complete remaining objectives or finish the quest before closing.
                var sceneKey = dialog.CurrentOverlaySceneKey;
                if (!string.IsNullOrEmpty(sceneKey))
                {
                    var m = Regex.Match(sceneKey, @"^quest:(\d+):post$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        var questIdStr = m.Groups[1].Value;
                        if (int.TryParse(questIdStr, out var questId) && questId > 0)
                        {
                            try
                            {
                                var questInstance = character.Quests.FirstOrDefault(q => q.Id == questId && !q.Finished);
                                if (questInstance != null && questInstance.CurrentStep != null)
                                {
                                    var pending = questInstance.CurrentStep.Objectives?.Where(o => o != null && !o.Finished).ToArray() ?? Array.Empty<Stump.Server.WorldServer.Game.Quests.QuestObjective>();
                                    foreach (var obj in pending)
                                    {
                                        try { obj.CompleteObjective(); } catch (Exception ex) { logger.Error(ex, "[EndReplyParser] Completing objective {0} failed (quest {1}, char {2})", obj?.Template?.Id, questId, character.Id); }
                                    }

                                    if (pending.Length == 0)
                                    {
                                        try
                                        {
                                            var stepsList = questInstance.Template?.Steps?.ToList();
                                            if (stepsList != null && stepsList.Count > 0)
                                            {
                                                var idx = stepsList.FindIndex(s => s.Id == questInstance.CurrentStep.Id);
                                                if (idx >= 0 && idx < stepsList.Count - 1)
                                                {
                                                    // advance to next step (no explicit OnFinished for non-final step in current design)
                                                    questInstance.ChangeQuestStep(stepsList[idx + 1]);
                                                }
                                                else
                                                {
                                                    // last step -> finish quest (grants rewards via OnFinished)
                                                    questInstance.CurrentStep.FinishQuest();
                                                }
                                            }
                                            else
                                            {
                                                questInstance.CurrentStep.FinishQuest();
                                            }
                                        }
                                        catch (Exception ex)
                                        {
                                            logger.Error(ex, "[EndReplyParser] Step progression/finish failed for quest {0} (char {1})", questId, character.Id);
                                        }
                                    }

                                    ReplyParserLogger.LogSuccess("end#quest-post", character, dialog);
                                }
                            }
                            catch (Exception ex)
                            {
                                ReplyParserLogger.LogError("end#quest-post", character, dialog, "Exception while completing quest on post scene", ex);
                            }
                        }
                    }
                }

                dialog.Close();
                ReplyParserLogger.LogSuccess("end", character, dialog);
            }
            catch (System.Exception ex)
            {
                ReplyParserLogger.LogError("end", character, dialog, "Failed to close dialog", ex);
            }
        }
    }
}

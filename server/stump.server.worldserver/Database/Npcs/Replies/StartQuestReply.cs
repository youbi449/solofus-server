using System;
using System.Linq;
using NLog;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Quests;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;

namespace Stump.Server.WorldServer.Database.Npcs.Replies
{
    [Discriminator("Quest", typeof(NpcReply), typeof(NpcReplyRecord))]
    public class StartQuestReply : NpcReply
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        public StartQuestReply(NpcReplyRecord record)
            : base(record)
        {
        }

        public int StepId
        {
            get { return Record.GetParameter<int>(0); }
            set { Record.SetParameter(0, value); }
        }

        public override bool CanShow(Npc npc, Character character)
        {
            if (!base.CanShow(npc, character))
                return false;

            var template = QuestManager.Instance.GetQuestTemplateWithStepId(StepId);
            if (template == null)
            {
                logger.Warn($"[StartQuestReply] CanShow: missing QuestTemplate for StepId={StepId} (Character={character?.Name}, NpcTemplate={npc?.Template?.Id}).");
                return false;
            }

            var existing = character.Quests.FirstOrDefault(x => x.Template.Id == template.Id);

            if (existing == null)
            {
                // No existing quest: only show if this is the first step
                var templateStepIds = template.StepIds ?? Array.Empty<int>();
                var isFirstStep = templateStepIds.Length > 0 && templateStepIds[0] == StepId;

                if (isFirstStep)
                {
                    logger.Debug($"[StartQuestReply] CanShow: StepId={StepId} is first step, no existing quest → SHOW (Character={character?.Name}).");
                    return true;
                }
                else
                {
                    logger.Debug($"[StartQuestReply] CanShow: StepId={StepId} is not first step (first={templateStepIds.FirstOrDefault()}), no existing quest → HIDE (Character={character?.Name}).");
                    return false;
                }
            }

            if (existing.Finished)
            {
                var allowRepeat = template.RepeatType > 0;
                logger.Debug($"[StartQuestReply] CanShow: quest finished → {(allowRepeat ? "SHOW (repeatable)" : "HIDE (not repeatable)")} (TemplateId={template.Id}, StepId={StepId}, Character={character?.Name}).");
                return allowRepeat;
            }

            var stepIds = template.StepIds ?? Array.Empty<int>();
            var currentStepId = existing.CurrentStep?.Template?.Id ?? -1;
            var currentIndex = Array.IndexOf(stepIds, currentStepId);
            var targetIndex = Array.IndexOf(stepIds, StepId);

            if (targetIndex == -1)
            {
                logger.Warn($"[StartQuestReply] CanShow: StepId={StepId} not found in QuestTemplate {template.Id} step list. Hiding reply to avoid invalid transitions (Character={character?.Name}).");
                return false;
            }

            if (currentIndex == -1)
            {
                logger.Warn($"[StartQuestReply] CanShow: current step {currentStepId} not found in QuestTemplate {template.Id}. Fallback to hiding reply (Character={character?.Name}).");
                return false;
            }

            if (targetIndex <= currentIndex)
            {
                logger.Debug($"[StartQuestReply] CanShow: StepId={StepId} already reached/past (currentStepIndex={currentIndex}, targetIndex={targetIndex}) → HIDE (Character={character?.Name}).");
                return false;
            }

            if (targetIndex > currentIndex + 1)
            {
                logger.Debug($"[StartQuestReply] CanShow: StepId={StepId} is not the immediate next step (currentStepIndex={currentIndex}, targetIndex={targetIndex}) → HIDE (Character={character?.Name}).");
                return false;
            }

            logger.Debug($"[StartQuestReply] CanShow: StepId={StepId} is the next step after currentStepId={currentStepId} → SHOW (Character={character?.Name}).");
            return true;
        }

        public override bool CanExecute(Npc npc, Character character)
        {
            if (!base.CanExecute(npc, character))
            {
                logger.Debug($"[StartQuestReply] CanExecute blocked by base criteria (StepId={StepId}, Character={character?.Name}, NpcTemplate={npc?.Template?.Id}).");
                return false;
            }

            // Allow starting repeatable quests even if the player has a finished record
            var template = QuestManager.Instance.GetQuestTemplateWithStepId(StepId);
            if (template == null)
            {
                logger.Error($"[StartQuestReply] CanExecute: missing QuestTemplate for StepId={StepId} (Character={character?.Name}, NpcTemplate={npc?.Template?.Id}).");
                return false;
            }

            var existing = character.Quests.FirstOrDefault(x => x.Template.Id == template.Id);
            logger.Debug($"[StartQuestReply] CanExecute: templateId={template.Id}, repeatType={template.RepeatType}, repeatLimit={template.RepeatLimit}, hasExisting={(existing!=null)}, finished={(existing?.Finished ?? false)} (Character={character?.Name}).");

            if (existing == null)
            {
                logger.Debug($"[StartQuestReply] CanExecute: no existing quest record → ALLOW start (StepId={StepId}, Character={character?.Name}).");
                return true; // no record, can start
            }

            if (!existing.Finished)
            {
                var stepIds = template.StepIds ?? Array.Empty<int>();
                var currentStepId = existing.CurrentStep?.Template?.Id ?? -1;
                var currentIndex = Array.IndexOf(stepIds, currentStepId);
                var targetIndex = Array.IndexOf(stepIds, StepId);

                if (targetIndex == -1)
                {
                    logger.Warn($"[StartQuestReply] CanExecute: StepId={StepId} not found in QuestTemplate {template.Id}. Blocking execution (Character={character?.Name}).");
                    return false;
                }

                if (currentIndex == -1)
                {
                    logger.Warn($"[StartQuestReply] CanExecute: current step {currentStepId} not found in QuestTemplate {template.Id}. Blocking execution (Character={character?.Name}).");
                    return false;
                }

                if (targetIndex <= currentIndex)
                {
                    logger.Debug($"[StartQuestReply] CanExecute: StepId={StepId} already reached/past (currentStepIndex={currentIndex}, targetIndex={targetIndex}) → BLOCK (Character={character?.Name}).");
                    return false;
                }

                if (targetIndex > currentIndex + 1)
                {
                    logger.Debug($"[StartQuestReply] CanExecute: StepId={StepId} skips steps (currentStepIndex={currentIndex}, targetIndex={targetIndex}) → BLOCK (Character={character?.Name}).");
                    return false;
                }

                logger.Debug($"[StartQuestReply] CanExecute: quest active, transitioning to next step (currentStepId={currentStepId}, nextStepId={StepId}) → ALLOW (Character={character?.Name}).");
                return true;
            }

            // Finished quest: allow restart if repeatable
            var allow = template.RepeatType > 0;
            if (!allow)
                logger.Debug($"[StartQuestReply] CanExecute: quest finished but not repeatable → BLOCK (TemplateId={template.Id}, Character={character?.Name}).");
            else
                logger.Debug($"[StartQuestReply] CanExecute: quest finished and repeatable → ALLOW restart (TemplateId={template.Id}, Character={character?.Name}).");
            return allow;
        }

        public override bool Execute(Npc npc, Character character)
        {
            if(base.Execute(npc, character))
            {
                // Restart logic: if an existing finished quest record exists, reset and change step
                var template = QuestManager.Instance.GetQuestTemplateWithStepId(StepId);
                if (template == null)
                {
                    logger.Error($"[StartQuestReply] Execute: missing QuestTemplate for StepId={StepId}. Attempting direct StartQuest.");
                }
                var existing = template != null ? character.Quests.FirstOrDefault(x => x.Template.Id == template.Id) : null;

                if (existing != null && existing.Finished)
                {
                    logger.Debug($"[StartQuestReply] Execute: restarting finished quest (QuestId={existing.Id}, TemplateId={template.Id}, StepId={StepId}, Character={character?.Name}).");
                    existing.Finished = false;
                    var step = QuestManager.Instance.GetQuestStep(StepId);
                    if (step == null)
                    {
                        logger.Error($"[StartQuestReply] Execute: missing QuestStep for StepId={StepId}. Falling back to StartQuest.");
                        character.StartQuest(StepId);
                        // Try to send StepStarted even on fallback
                        var qtpl = QuestManager.Instance.GetQuestTemplateWithStepId(StepId);
                        if (qtpl != null)
                            ContextRoleplayHandler.SendQuestStepStartedMessage(character.Client, (ushort)qtpl.Id, (ushort)StepId);
                    }
                    else
                    {
                        existing.ChangeQuestStep(step);
                        ContextRoleplayHandler.SendQuestStepStartedMessage(character.Client, (ushort)template.Id, (ushort)StepId);
                    }
                    character.SendInformationMessage(Stump.DofusProtocol.Enums.TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 54, existing.Template?.NameId ?? existing.Id);
                }
                else
                {
                    logger.Debug($"[StartQuestReply] Execute: starting quest from scratch (StepId={StepId}, Character={character?.Name}).");
                    character.StartQuest(StepId);
                    var qtpl = QuestManager.Instance.GetQuestTemplateWithStepId(StepId);
                    if (qtpl != null)
                        ContextRoleplayHandler.SendQuestStepStartedMessage(character.Client, (ushort)qtpl.Id, (ushort)StepId);
                }

                ContextRoleplayHandler.SendRefreshMapQuestWithout(character.Client, QuestManager.Instance.GetQuestTemplateWithStepId(StepId).Id);
                return true;
            }

            logger.Debug($"[StartQuestReply] Execute: base.Execute returned false (StepId={StepId}, Character={character?.Name}).");
            return false;
        }
    }
}
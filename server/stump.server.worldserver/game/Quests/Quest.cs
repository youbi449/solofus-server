using System.Linq;
using NLog;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.DofusProtocol.Messages;
using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Quests
{
    public class Quest
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private QuestRecord m_record;
        public Quest(Character owner, QuestRecord record)
        {
            m_record = record;

            Owner = owner;
            Template = QuestManager.Instance.GetQuestTemplate(record.QuestId);

            if (Template == null)
            {
                logger.Error($"Quest id {record.QuestId} doesn't exist");
                return;
            }

            var stepTemplate = QuestManager.Instance.GetQuestStep(record.StepId);
            if (stepTemplate == null)
            {
                logger.Warn($"Quest step id {record.StepId} missing for quest {record.QuestId}. Falling back to first available step.");
                stepTemplate = Template.Steps?.FirstOrDefault();

                if (stepTemplate == null)
                {
                    logger.Error($"Quest {record.QuestId} has no steps available. Character {owner?.Name ?? "unknown"} will drop the quest.");
                    return;
                }

                // Realign the persisted record so future loads no longer reference the missing step.
                record.StepId = stepTemplate.Id;
            }

            CurrentStep = new QuestStep(this, stepTemplate, ObjectivesStatus);
        }

        public Quest(Character owner, QuestStepTemplate step)
        {
            m_record = new QuestRecord()
            {
                Finished = false,
                QuestId = step.QuestId,
                StepId = step.Id,
                OwnerId = owner.Id,
                IsNew = true
            };
            Template = QuestManager.Instance.GetQuestTemplate(step.QuestId);
            Owner = owner;
            CurrentStep = new QuestStep(this, step);
        }

        public Character Owner
        {
            get;
            private set;
        }

        public ushort Id => (ushort)(Template?.Id ?? m_record?.QuestId ?? 0);

        public QuestTemplate Template
        {
            get;
            private set;
        }

        public bool Finished
        {
            get
            {
                return m_record.Finished;
            }
            set { m_record.Finished = value; }
        }

        public QuestStep CurrentStep
        {
            get;
            private set;
        }

        private List<QuestObjectiveStatus> ObjectivesStatus
        {
            get { return m_record.Objectives; }
        }

        public void ChangeQuestStep(QuestStepTemplate step)
        {
            CurrentStep?.CancelQuest();
            CurrentStep = new QuestStep(this, step);
            m_record.StepId = step.Id;
        }

        public QuestActiveInformations GetQuestActiveInformations()
        {
            if (Template == null || CurrentStep == null)
            {
                logger.Warn(
                    "[Quest] Unable to build QuestActiveInformations for questId={0} (owner={1}) because Template or CurrentStep is null",
                    m_record?.QuestId,
                    Owner?.Name ?? "unknown");
                return new QuestActiveInformations((ushort)(m_record?.QuestId ?? 0));
            }

            var objectiveInfos = CurrentStep.Objectives.Select(x => x.GetQuestObjectiveInformations()).ToArray();
            return new QuestActiveDetailedInformations((ushort)Id, (ushort)CurrentStep.Id, objectiveInfos);
        }

        public void Save(ORM.Database database)
        {
            if (Owner == null || Template == null || CurrentStep == null)
            {
                logger.Warn(
                    "[Quest] Skipping save for questId={0} (owner={1}) because Template or CurrentStep is null",
                    m_record?.QuestId,
                    Owner?.Name ?? "unknown");
                return;
            }

            if (m_record.Id != 0 && !m_record.IsDirty &&
                !CurrentStep.Objectives.Any(objective => objective.ObjectiveRecord.Id == 0 || objective.ObjectiveRecord.IsDirty))
                return;

            WorldServer.Instance.IOTaskPool.ExecuteInContext(() =>
            {
                // L'ID du record indique déjà si la ligne doit être créée ou mise à jour.
                // L'ancienne recherche de toutes les quêtes créait une boucle coûteuse.
                if (m_record.Id == 0 || m_record.IsDirty)
                {
                    m_record.IsNew = false;
                    database.Save(m_record);
                    m_record.IsDirty = false;
                }

                CurrentStep.Save(database); // Save de l'étape
            });
        }
    }
}

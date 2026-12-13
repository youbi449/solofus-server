using System;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.DofusProtocol.Messages;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.DofusProtocol.Enums;
using Stump.Core.Reflection;

namespace Stump.Server.WorldServer.Game.Quests
{
    public abstract class QuestObjective
    {
        public QuestObjective(Character character, QuestObjectiveTemplate template, bool finished)
        {
            Character = character;
            Template = template;
            Finished = finished;
            ObjectiveRecord = new QuestObjectiveStatus()
            {
                QuestId = StepTemplate.QuestId,
                ObjectiveId = Template.Id,
                Status = Finished,
                OwnerId = character.Id,
                Completion = 0,
                IsNew = true
            };
        }

        public QuestObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus record)
        {
            Character = character;
            Template = template;
            ObjectiveRecord = record;
            Finished = record.Status;
        }

        public QuestObjectiveStatus ObjectiveRecord
        {
            get;
            set;
        }

        public QuestObjectiveTemplate Template
        {
            get;
        }

        public bool Finished
        {
            get;
            private set;
        }

        public Character Character
        {
            get;
            set;
        }


        public QuestStepTemplate StepTemplate
        {
            get { return QuestManager.Instance.GetQuestStep(Template.StepId); }
        }

        public abstract void EnableObjective();
        public abstract void DisableObjective();
        public abstract bool CanSee();
        public abstract int Completion();

        /// <summary>
        /// Determine si l'objectif est satisfait (ex: items en inventaire) même s'il n'est pas encore validé formellement.
        /// Utilisé pour l'affichage des marqueurs (allumer le ? si le joueur a les items).
        /// </summary>
        public virtual bool IsSatisfied()
        {
            return Finished;
        }

        public virtual void CompleteObjective()
        {
            OnCompleted();
        }

        public event Action<QuestObjective> Completed;
        public abstract QuestObjectiveInformations GetQuestObjectiveInformations();

        protected void SendProgressUpdate()
        {
            if (Finished || Character?.Client == null || Template == null)
                return;

            var questTemplate = QuestManager.Instance.GetQuestTemplateWithStepId(Template.StepId);
            if (questTemplate == null)
                return;

            var quest = Character.Quests.FirstOrDefault(x =>
                x != null &&
                !x.Finished &&
                x.Id == questTemplate.Id &&
                x.CurrentStep != null &&
                x.CurrentStep.Id == Template.StepId);

            if (quest == null)
                return;

            Character.Client.Send(new QuestStepInfoMessage(quest.GetQuestActiveInformations()));
        }

        protected virtual void OnCompleted()
        {
            DisableObjective();
            ObjectiveRecord.Status = true;
            Finished = true;

            var questTemplate = QuestManager.Instance.GetQuestTemplateWithStepId(Template.StepId);
            if (questTemplate == null || Character?.Client == null)
            {
                Completed?.Invoke(this);
                return;
            }

            // Invalidate quest overlay cache so next QuestListRequest sends fresh data
            var questId = questTemplate.Id;
            Character.Client.InvalidateQuestOverlayCache(questId);
            ContextRoleplayHandler.SendRefreshMapQuestWithout(Character.Client, questId);
            ContextRoleplayHandler.SendQuestObjectiveValidatedMessage(Character.Client, (ushort)questId, (ushort)Template.Id);
            Completed?.Invoke(this);

            var quest = Character.Quests.FirstOrDefault(x => x.Id == questId && !x.Finished && x.CurrentStep != null && x.CurrentStep.Id == Template.StepId);
            if (quest != null)
            {
                Character.Client.Send(new QuestStepInfoMessage(quest.GetQuestActiveInformations()));
            }
        }

        public void Save(ORM.Database database)
        {
            if (ObjectiveRecord.Id != 0 && !ObjectiveRecord.IsDirty)
                return;

            WorldServer.Instance.IOTaskPool.ExecuteInContext(() =>
            {
                // L'ID du record indique déjà si la ligne doit être créée ou mise à jour.
                // L'ancienne recherche de tous les objectifs répétait une requête par objectif.
                ObjectiveRecord.IsNew = false;
                database.Save(ObjectiveRecord);
                ObjectiveRecord.IsDirty = false;
            });
        }
    }
}

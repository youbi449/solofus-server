using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Quests;
using System.Collections.Generic;
using NLog;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Handlers.Characters;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Quests
{
    public class QuestStep
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public event Action<QuestStep> Finished;

        public QuestStep(Quest quest, QuestStepTemplate template)
        {
            if (template == null)
            {
                logger.Error($"QuestStep created with null template for quest {quest?.Template?.Id}. The quest data is inconsistent.");
                Quest = quest;
                Template = null;
                Objectives = new List<QuestObjective>();
                Rewards = Array.Empty<QuestReward>();
                return;
            }

            Quest = quest;
            Template = template;
            logger.Debug($"[QuestStep] Constructor (no status): stepId={template.Id}, Template.Objectives={template.Objectives?.Length ?? 0}, Template.ObjectiveIdsCSV={template.ObjectiveIdsCSV}");
            Objectives = template.Objectives?
                .Where(x => !x.IsTriggeredByObjective)
                .Select(x => x.GenerateObjective(Quest.Owner))
                .Where(x => x != null)
                .ToList() ?? new List<QuestObjective>();
            logger.Debug($"[QuestStep] Constructor (no status): stepId={template.Id}, Objectives.Count={Objectives.Count}");
            Rewards = template.Rewards != null && template.Rewards.Length > 0
                ? template.Rewards.Select(x => new QuestReward(x)).ToArray()
                : Array.Empty<QuestReward>();

            foreach (var objective in Objectives)
            {
                if (!objective.Finished)
                {
                    objective.Completed += OnObjectiveCompleted;
                    objective.EnableObjective();
                }
            }
        }

        public QuestStep(Quest quest, QuestStepTemplate template, List<QuestObjectiveStatus> status)
        {
            if (template == null)
            {
                logger.Error($"QuestStep (with status) created with null template for quest {quest?.Template?.Id}. The quest data is inconsistent.");
                Quest = quest;
                Template = null;
                Objectives = new List<QuestObjective>();
                Rewards = Array.Empty<QuestReward>();
                return;
            }

            Quest = quest;
            Template = template;
            Objectives = new List<QuestObjective>();

            if (status != null && status.Count > 0)
            {
                foreach (var objectiveStatus in status)
                {
                    var objectiveTemplate = QuestManager.Instance.GetObjectiveTemplate(objectiveStatus.ObjectiveId);
                    if (objectiveTemplate == null)
                    {
                        logger.Warn($"Objective template {objectiveStatus.ObjectiveId} missing for quest step {template.Id}. Skipping.");
                        continue;
                    }

                    if (objectiveTemplate.StepId != template.Id)
                    {
                        logger.Warn($"Objective template {objectiveStatus.ObjectiveId} references step {objectiveTemplate.StepId} instead of {template.Id}. Skipping.");
                        continue;
                    }

                    var objective = objectiveTemplate.GenerateObjective(Quest.Owner, objectiveStatus);
                    if (objective != null)
                    {
                        Objectives.Add(objective);
                    }
                }
            }

            if (Template?.Objectives != null)
            {
                var existing = Objectives.ToDictionary(x => x.Template.Id, x => x);
                var added = 0;

                foreach (var objectiveTemplate in Template.Objectives.Where(x => !x.IsTriggeredByObjective))
                {
                    if (existing.ContainsKey(objectiveTemplate.Id))
                    {
                        continue;
                    }

                    var objective = objectiveTemplate.GenerateObjective(Quest.Owner);
                    if (objective != null)
                    {
                        Objectives.Add(objective);
                        added++;
                    }
                }

                if (added > 0)
                {
                    logger.Info($"[QuestStep] Added {added} objective(s) from template for questId={quest?.Template?.Id} stepId={template.Id} (owner={quest?.Owner?.Name ?? "unknown"}).");
                }
            }

            Rewards = template.Rewards != null && template.Rewards.Length > 0
                ? template.Rewards.Select(x => new QuestReward(x)).ToArray()
                : Array.Empty<QuestReward>();

            foreach (var objective in Objectives)
            {
                if (!objective.Finished)
                {
                    objective.Completed += OnObjectiveCompleted;
                    objective.EnableObjective();
                }
            }
        }

        public int Id => Template.Id;

        public Quest Quest
        {
            get;
            set;
        }

        public QuestStepTemplate Template
        {
            get;
            set;
        }

        public List<QuestObjective> Objectives
        {
            get;
            set;
        }

        public QuestReward[] Rewards
        {
            get;
            set;
        }

        /// <summary>
        /// Indique si la quête attend que le joueur retourne voir le NPC pour valider.
        /// True quand tous les objectifs sont remplis mais RequireTurnIn est activé.
        /// </summary>
        public bool WaitingForTurnIn
        {
            get;
            private set;
        }

        /// <summary>
        /// Tente de valider la quête via un NPC.
        /// Retourne true si la quête a été validée avec succès.
        /// </summary>
        /// <param name="npcId">L'ID du NPC qui tente de valider la quête</param>
        public bool TryTurnIn(int npcId = 0)
        {
            if (!WaitingForTurnIn)
            {
                logger.Debug($"[QuestStep] TryTurnIn called for quest {Quest.Id} step {Id}, but not waiting for turn-in");
                return false;
            }

            // Vérifier si le NPC est correct (si TurnInNpcId est spécifié)
            if (Template.TurnInNpcId > 0 && npcId != Template.TurnInNpcId)
            {
                logger.Debug($"[QuestStep] TryTurnIn called for quest {Quest.Id} step {Id} from NPC {npcId}, but expected NPC {Template.TurnInNpcId}");
                return false;
            }

            logger.Info($"[QuestStep] Quest {Quest.Id} step {Id} turned in via NPC {npcId}");
            WaitingForTurnIn = false;
            FinishQuest();
            return true;
        }

        private void OnObjectiveCompleted(QuestObjective obj)
        {
            if (obj.Template.TriggeredByObjectiveId > 0)
            {
                var objective = QuestManager.Instance.GetObjectiveTemplate(obj.Template.TriggeredByObjectiveId).GenerateObjective(Quest.Owner);
                Objectives.Add(objective);
                objective.Completed += OnObjectiveCompleted;
                objective.EnableObjective();
            }
            Quest.Owner.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 55, Quest.Template.Id);
            if (Objectives.All(x => x.ObjectiveRecord.Status))
            {
                var client = Quest.Owner?.Client;
                if (client != null)
                {
                    ContextRoleplayHandler.SendQuestStepValidatedMessage(client, (ushort)Quest.Id, (ushort)Id);
                }

                // Tous les objectifs sont remplis
                if (Quest.Template.Steps.Last() == Template)
                {
                    // Dernière étape: vérifier si on doit retourner voir le NPC
                    if (Template.RequireTurnIn)
                    {
                        // Le joueur doit retourner voir le NPC pour valider
                        WaitingForTurnIn = true;
                        logger.Info($"[QuestStep] Quest {Quest.Id} step {Id} all objectives completed, waiting for turn-in to NPC (TurnInNpcId={Template.TurnInNpcId})");
                        // Envoyer un message au client pour indiquer qu'il faut retourner voir le NPC
                        Quest.Owner.SendServerMessage("Retournez voir le donneur de quête pour valider et récupérer votre récompense.");
                    }
                    else
                    {
                        // Pas de turn-in requis, finir la quête automatiquement
                        FinishQuest();
                    }
                }
                else
                {
                    var nextStep = Quest.Template.Steps[Quest.Template.Steps.ToList().IndexOf(Template) + 1];
                    Quest.ChangeQuestStep(nextStep);

                    if (client != null)
                    {
                        client.InvalidateQuestOverlayCache(Quest.Id);
                        SendCurrentStepOverlayAndInfo(client);
                        ContextRoleplayHandler.SendQuestStepStartedMessage(client, (ushort)Quest.Id, (ushort)nextStep.Id);
                    }

                    Quest.Owner.SendMapNpcsQuestStatusUpdate();
                }
            }
        }

        public void FinishQuest()
        {
            OnFinished();
            Quest.Finished = true;
            Quest.Owner.QuestCompleted(Quest);
            if (Quest.Owner?.Client != null)
            {
                Quest.Owner.Client.InvalidateQuestOverlayCache(Quest.Id);
                Quest.Owner.Client.Send(new QuestValidatedMessage((ushort)Quest.Id));
            }
            Quest.Owner.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 56, Quest.Id);
        }

        public void CancelQuest()
        {
            OnFinished();
        }

        private void GiveRewards()
        {
            logger.Info($"[QuestStep] GiveRewards: Quest {Quest.Id} Step {Id} has {Rewards?.Length ?? 0} reward(s)");
            if (Rewards != null && Rewards.Length > 0)
            {
                var rewardIds = string.Join(",", Rewards.Select(r => r.Template?.Id.ToString() ?? "null"));
                logger.Info($"[QuestStep] GiveRewards: RewardIds=[{rewardIds}]");
            }
            foreach (var reward in Rewards)
            {
                reward.GiveReward(Quest.Owner);
            }
        }

        public QuestActiveInformations GetQuestActiveInformations()
        {
            logger.Debug($"[QuestStep] GetQuestActiveInformations: questId={Quest.Id}, stepId={Id}, Objectives.Count={Objectives.Count}");
            var list = new List<QuestObjectiveInformations>(Objectives.Count);
            foreach (var o in Objectives)
            {
                var inf = o.GetQuestObjectiveInformations();
                ushort cur = 0;
                ushort max = 0;
                var wc = inf as QuestObjectiveInformationsWithCompletion;
                if (wc != null)
                {
                    cur = wc.CurCompletion;
                    max = wc.MaxCompletion;
                }
                var dialogParamsStr = inf.DialogParams != null ? string.Join(",", inf.DialogParams) : "null";
                logger.Debug($"[QuestStep] Objective sent: questId={Quest.Id}, stepId={Id}, objectiveId={o.ObjectiveRecord.ObjectiveId}, status={(inf.ObjectiveStatus ? 1 : 0)}, type={o.Template.Type}, class={o.GetType().Name}, dialogParams=[{dialogParamsStr}], completion={(wc != null ? cur + "/" + max : "-")}");
                list.Add(inf);
            }
            var objectiveInfos = list.ToArray();
            logger.Debug($"[QuestStep] GetQuestActiveInformations: objectiveInfos.Length={objectiveInfos.Length}");
            return new QuestActiveDetailedInformations((ushort)Quest.Id, (ushort)Id, objectiveInfos);
        }

        protected virtual void OnFinished()
        {
            foreach (var objective in Objectives)
            {
                objective.Completed -= OnObjectiveCompleted;
                objective.DisableObjective();
            }
            Finished?.Invoke(this);

            var kamasReward = Math.Max(0d, CalculateWonKamas());
            var kamasWon = (ulong)Math.Floor(kamasReward);
            Quest.Owner.Inventory.AddKamas(kamasWon);
            if (kamasWon > 0)
            {
                Quest.Owner.SendInformationMessage(
                    TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE,
                    45,
                    kamasWon);
            }

            var xpReward = Math.Max(0d, CaclulateWonXp());
            var xpWon = (long)Math.Floor(xpReward);
            Quest.Owner.AddExperience(xpWon);
            if (xpWon > 0)
            {
                if (Quest.Owner?.Client != null)
                {
                    CharacterHandler.SendCharacterExperienceGainMessage(
                        Quest.Owner.Client, (ulong)xpWon, 0UL, 0UL, 0UL);
                }
            }

            GiveRewards();
            Quest.Owner.RefreshStats();
        }

        private void SendCurrentStepOverlayAndInfo(WorldClient client)
        {
            if (client == null || Quest == null || Quest.CurrentStep == null)
                return;

            var stepTemplate = Quest.CurrentStep.Template;
            if (Quest.Template != null)
            {
                ClientOverlayService.Instance.SendQuestOverlay(client, new[] { Quest.Template });
            }

            if (Quest.CurrentStep.Objectives != null && Quest.CurrentStep.Objectives.Count > 0)
            {
                ClientOverlayService.Instance.SendQuestObjectivesOverlay(client, Quest.CurrentStep.Objectives);

                var typeIds = Quest.CurrentStep.Objectives
                    .Where(o => o?.Template != null)
                    .Select(o => o.Template.TypeId)
                    .Where(id => id > 0)
                    .Distinct()
                    .ToArray();
                if (typeIds.Length > 0)
                {
                    ClientOverlayService.Instance.SendQuestObjectiveTypesOverlay(client, typeIds);
                }
            }

            if (stepTemplate != null)
            {
                if (stepTemplate.Rewards != null && stepTemplate.Rewards.Length > 0)
                {
                    ClientOverlayService.Instance.SendQuestStepRewardsOverlay(client, stepTemplate, stepTemplate.Rewards);
                }

                ClientOverlayService.Instance.SendQuestStepsOverlay(client, new[] { stepTemplate });
            }

            client.Send(new QuestStepInfoMessage(Quest.GetQuestActiveInformations()));
        }

        private double CalculateWonKamas()
        {
            var lvl = Template.KamasScaleWithPlayerLevel ? Quest.Owner.Level : Template.OptimalLevel;
            var duration = Template.Duration > 0 ? Template.Duration : 1d;
            return Math.Floor((Math.Pow(lvl, 2) + 20 * lvl - 20) * Template.KamasRatio * duration);
        }

        private double CaclulateWonXp()
        {
            if (Quest.Owner.Level > Template.OptimalLevel)
            {
                var rewardLevel = Math.Min(Quest.Owner.Level, Template.OptimalLevel * 0.7);
                var fixeOptimalLevelExperienceReward = GetFixeExperienceReward(Template.OptimalLevel, Template.Duration, Template.XpRatio);
                var fixeLevelExperienceReward = GetFixeExperienceReward((int)rewardLevel, Template.Duration, Template.XpRatio);
                var reducedOptimalExperienceReward = (1 - 0.7) * fixeOptimalLevelExperienceReward;
                var reducedExperienceReward = 0.7 * fixeLevelExperienceReward;
                var sumExperienceRewards = Math.Floor(reducedOptimalExperienceReward + reducedExperienceReward);
                return Math.Floor(sumExperienceRewards * 2.25);
            }
            else
                return Math.Floor(GetFixeExperienceReward(Quest.Owner.Level, Template.Duration, Template.XpRatio));
        }

        private double GetFixeExperienceReward(int level, double duration, double xpRatio)
        {
            var levelPow = Math.Pow(100 + 2 * level, 2);
            var safeDuration = duration > 0 ? duration : 1d;
            var result = level * levelPow / 20 * safeDuration * xpRatio;
            return result;
        }

        public void Save(ORM.Database database)
        {
            foreach (var objective in Objectives)
                objective.Save(database);
        }
    }
}

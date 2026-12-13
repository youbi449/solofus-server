using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Cache;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Quests;
using Stump.Server.WorldServer.Game.Npcs.Profiles;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs
{
    public sealed class Npc : RolePlayActor, IInteractNpc, IContextDependant
    {
        private const int PrudentyNpcId = 2881;
        private const short PrudentyUnsafeBonesId = 3200;
        private static readonly ActorLook PrudentyFallbackLook = ActorLook.Parse("{3279|||85}");
        private readonly List<NpcAction> m_actions = new List<NpcAction>();

        public Npc(int id, NpcTemplate template, ObjectPosition position, ActorLook look)
        {
            Id = id;
            Template = template;
            Position = position;
            Look = look;

            m_gameContextActorInformations = new ObjectValidator<GameContextActorInformations>(BuildGameContextActorInformations);
            m_actions.AddRange(Template.Actions);
        }

        public Npc(int id, NpcSpawn spawn)
            : this(id, spawn.Template, spawn.GetPosition(), spawn.Look)
        {
            Spawn = spawn;
        }


        public NpcTemplate Template
        {
            get;
        }

        public NpcSpawn Spawn
        {
            get;
        }

        public override int Id
        {
            get;
            protected set;
        }

        public int TemplateId => Template.Id;

        public override ActorLook Look
        {
            get;
            set;
        }

        public List<NpcAction> Actions => m_actions;

        public event Action<Npc, NpcActionTypeEnum, NpcAction, Character> Interacted;

        private void OnInteracted(NpcActionTypeEnum actionType, NpcAction action, Character character)
        {
            character.OnInteractingWith(this, actionType, action);
            var handler = Interacted;
            if (handler != null) handler(this, actionType, action, character);
        }

        public void Refresh()
        {
            m_gameContextActorInformations.Invalidate();

            if (Map != null)
                Map.Refresh(this);
        }

        public void InteractWith(NpcActionTypeEnum actionType, Character dialoguer)
        {
            if (!CanInteractWith(actionType, dialoguer))
                return;

            // Feature: NPC Primary Actions System (Phase 11)
            // Route action through Overlay Profile if supported
            var profile = NpcProfileCache.Instance.Get(TemplateId);
            if (profile != null && profile.SupportsAction(actionType))
            {
                // Check if it's a non-talk action that needs special handling
                var primaryAction = profile.GetPrimaryActions()
                    .FirstOrDefault(a => a.GetActionTypeEnum() == actionType);

                if (primaryAction != null)
                {
                    // For non-TALK actions, we need to route through the appropriate system
                    switch (actionType)
                    {
                        case NpcActionTypeEnum.ACTION_BUY_SELL:
                            // Try to find legacy shop action, or fallback to talk
                            var shopAction = Actions.FirstOrDefault(a => a.ActionType.Contains(NpcActionTypeEnum.ACTION_BUY_SELL) && a.CanExecute(this, dialoguer));
                            if (shopAction != null)
                            {
                                shopAction.Execute(this, dialoguer);
                                OnInteracted(actionType, shopAction, dialoguer);
                                return;
                            }
                            // If no legacy shop action, route through overlay dialog with shop context
                            break;

                        case NpcActionTypeEnum.ACTION_EXCHANGE:
                        case NpcActionTypeEnum.ACTION_DROP_COLLECT_PET:
                        case NpcActionTypeEnum.ACTION_RESURRECT_PET:
                        case NpcActionTypeEnum.ACTION_TRADE_MOUNT:
                        case NpcActionTypeEnum.ACTION_VIEW_HOUSES:
                        case NpcActionTypeEnum.ACTION_VIEW_PADDOCK:
                            // These actions require legacy action handlers for now
                            var legacyAction = Actions.FirstOrDefault(a => a.ActionType.Contains(actionType) && a.CanExecute(this, dialoguer));
                            if (legacyAction != null)
                            {
                                legacyAction.Execute(this, dialoguer);
                                OnInteracted(actionType, legacyAction, dialoguer);
                                return;
                            }
                            // Fallback to talk with action context
                            break;
                    }
                }
            }

            // If it's a TALK action and we have a profile, route through Overlay system
            if (actionType == NpcActionTypeEnum.ACTION_TALK &&
                (profile != null || BountyBoardDialogBuilder.IsBountyBoard(this)))
            {
                var hasLegacyAction = Actions.Any(entry => entry.ActionType.Contains(actionType));
                if (!hasLegacyAction)
                {
                    // Create a virtual action to bridge to the Overlay system
                    var virtualAction = new NpcTalkAction(new NpcActionRecord
                    {
                        Id = 0,
                        NpcId = TemplateId,
                        Type = "Talk",
                        Priority = 0
                    });

                    virtualAction.Execute(this, dialoguer);
                    OnInteracted(actionType, virtualAction, dialoguer);
                    return;
                }
            }

            // Fallback to legacy action system
            var action = Actions.Where(entry => entry.ActionType.Contains(actionType) && entry.CanExecute(this, dialoguer)).OrderBy(x => x.Priority).FirstOrDefault();
            if (action == null)
            {
                System.Console.WriteLine($"[DEBUG] InteractWith: No legacy action found for {actionType} on NPC {Id} (Template {TemplateId})");
                return;
            }

            action.Execute(this, dialoguer);
            OnInteracted(actionType, action, dialoguer);
        }

        public bool CanInteractWith(NpcActionTypeEnum action, Character dialoguer)
        {
            if (dialoguer.Map != Position.Map)
            {
                System.Console.WriteLine($"[DEBUG] CanInteractWith failed: Map mismatch. CharMap={dialoguer.Map?.Id}, NpcMap={Position.Map?.Id}");
                return false;
            }
            if (dialoguer.IsFighting() || dialoguer.IsInRequest() || dialoguer.IsGhost())
            {
                System.Console.WriteLine($"[DEBUG] CanInteractWith failed: State invalid. Fighting={dialoguer.IsFighting()}, Request={dialoguer.IsInRequest()}, Ghost={dialoguer.IsGhost()}");
                return false;
            }

            if (dialoguer.IsBusy())
                dialoguer.Dialog.Close();

            // Feature: NPC Primary Actions System (Phase 11)
            // Check if the action is supported via Overlay Profile's PrimaryActionsJson
            var profile = NpcProfileCache.Instance.Get(TemplateId);
            if (profile != null)
            {
                // If profile supports this action, allow it
                if (profile.SupportsAction(action))
                    return true;

                // Backward compatibility: TALK is always allowed if profile exists
                if (action == NpcActionTypeEnum.ACTION_TALK)
                    return true;
            }

            if (action == NpcActionTypeEnum.ACTION_TALK && BountyBoardDialogBuilder.IsBountyBoard(this))
                return true;

            if (Actions.Count == 0)
            {
                System.Console.WriteLine($"[DEBUG] CanInteractWith failed: No actions found for NPC {Id} (Template {TemplateId})");
                return false;
            }

            var hasAction = Actions.Any(entry => entry.ActionType.Contains(action));
            if (!hasAction)
            {
                System.Console.WriteLine($"[DEBUG] CanInteractWith failed: Action {action} not found in actions list. Available: {string.Join(", ", Actions.SelectMany(a => a.ActionType))}");
                return false;
            }

            var canExecute = Actions.Any(entry => entry.ActionType.Contains(action) && entry.CanExecute(this, dialoguer));
            if (!canExecute)
            {
                System.Console.WriteLine($"[DEBUG] CanInteractWith failed: Action {action} found but CanExecute returned false.");
                return false;
            }

            return true;
        }

        public void SpeakWith(Character dialoguer)
        {
            if (!CanInteractWith(NpcActionTypeEnum.ACTION_TALK, dialoguer))
                return;

            InteractWith(NpcActionTypeEnum.ACTION_TALK, dialoguer);
        }

        public override string ToString() => string.Format("{0} ({1}) [{2}]", Template.Name, Id, TemplateId);

        #region GameContextActorInformations

        private readonly ObjectValidator<GameContextActorInformations> m_gameContextActorInformations;

        private GameContextActorInformations BuildGameContextActorInformations() => new GameRolePlayNpcInformations(Id,
                                                   GetSafeEntityLook(),
                                                   GetEntityDispositionInformations(),
                                                   (ushort)Template.Id,
                                                   Template.Gender != 0,
                                                   (ushort)Template.SpecialArtworkId);

        private EntityLook GetSafeEntityLook()
        {
            if (Template.Id == PrudentyNpcId && Look != null && Look.BonesID == PrudentyUnsafeBonesId)
            {
                System.Console.WriteLine("[NPC-LOOK-GUARD] NPC 2881 uses unsafe look {3200}; sending fallback look {3279|||85}");
                return PrudentyFallbackLook.GetEntityLook();
            }

            return Look.GetEntityLook();
        }

        public override GameContextActorInformations GetGameContextActorInformations(Character character)
        {
            var profile = NpcProfileCache.Instance.Get(Template.Id);
            if (profile == null)
            {
                System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: No profile found");
                return BuildGameContextActorInformations();
            }

            var questScenes = profile.Scenes
                .Where(scene => scene != null && scene.IsEnabled && scene.IsQuestScene && scene.QuestId.HasValue)
                .GroupBy(scene => scene.QuestId.Value);

            System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: Found {questScenes.Count()} quest scene groups, Total scenes: {profile.Scenes.Count}");

            var questsToStart = new List<ushort>();
            var questsToValidate = new List<ushort>();

            foreach (var group in questScenes)
            {
                var questId = group.Key;
                var quest = character?.Quests?.FirstOrDefault(q => q.Template != null && q.Template.Id == questId);

                var hasStartScene = group.Any(scene => scene.Stage == NpcDialogScene.OverlayQuestStage.Start);
                var hasTurnInScene = group.Any(scene => scene.Stage == NpcDialogScene.OverlayQuestStage.TurnIn);

                System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: QuestId={questId}, hasStartScene={hasStartScene}, hasTurnInScene={hasTurnInScene}, playerHasQuest={quest != null}");

                if (quest == null)
                {
                    // Quête pas encore commencée - vérifier si le joueur peut la prendre
                    if (hasStartScene && character != null)
                    {
                        var questTemplate = QuestManager.Instance.GetQuestTemplate(questId);
                        if (questTemplate == null)
                        {
                            System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: QuestTemplate {questId} NOT FOUND in QuestManager!");
                        }
                        else
                        {
                            var canStart = CanStartQuest(character, questTemplate);
                            System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: QuestTemplate {questId} found, CanStart={canStart}, LevelMin={questTemplate.LevelMin}, LevelMax={questTemplate.LevelMax}, CharLevel={character.Level}");
                            if (canStart)
                            {
                                questsToStart.Add((ushort)questId);
                            }
                        }
                    }
                    continue;
                }

                if (quest.Finished)
                    continue;

                var lifecycleStage = DetermineQuestLifecycleStage(quest);
                if (lifecycleStage == QuestLifecycleStage.TurnIn && hasTurnInScene)
                {
                    questsToValidate.Add((ushort)questId);
                }
            }

            TryAddBountyBoardMarker(character, questsToStart);

            System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: questsToStart={questsToStart.Count}, questsToValidate={questsToValidate.Count}");

            if (questsToStart.Count == 0 && questsToValidate.Count == 0)
                return BuildGameContextActorInformations();

            System.Console.WriteLine($"[QuestMarker] NPC {Template.Id}: RETURNING GameRolePlayNpcWithQuestInformations with questsToStart=[{string.Join(",", questsToStart)}], questsToValidate=[{string.Join(",", questsToValidate)}]");

            return new GameRolePlayNpcWithQuestInformations(
                Id,
                GetSafeEntityLook(),
                GetEntityDispositionInformations(),
                (ushort)Template.Id,
                Template.Gender != 0,
                (ushort)Template.SpecialArtworkId,
                new GameRolePlayNpcQuestFlag(questsToValidate.ToArray(), questsToStart.ToArray()));
        }

        private void TryAddBountyBoardMarker(Character character, List<ushort> questsToStart)
        {
            if (character == null || questsToStart == null)
                return;

            if (!BountyBoardDialogBuilder.IsBountyBoard(this))
                return;

            BountyBoardQuestMarker.EnsureOverlay(character.Client);
            var questId = (ushort)BountyBoardQuestMarker.BOUNTY_BOARD_QUEST_ID;
            if (!questsToStart.Contains(questId))
            {
                questsToStart.Add(questId);
            }
        }

        private static QuestLifecycleStage DetermineQuestLifecycleStage(Quest quest)
        {
            if (quest == null)
                return QuestLifecycleStage.Start;

            if (quest.Finished)
                return QuestLifecycleStage.Post;

            var objectives = quest.CurrentStep?.Objectives;
            // Utiliser IsSatisfied() pour inclure les objectifs comme "Apporter des items" qui sont prêts mais pas encore validés
            if (objectives != null && objectives.Count > 0 && objectives.All(o => o.IsSatisfied()))
                return QuestLifecycleStage.TurnIn;

            return QuestLifecycleStage.Progress;
        }

        /// <summary>
        /// Vérifie si le personnage remplit les critères pour démarrer une quête.
        /// </summary>
        private static bool CanStartQuest(Character character, QuestTemplate questTemplate)
        {
            if (character == null || questTemplate == null)
                return false;

            // Vérifier le niveau minimum
            if (character.Level < questTemplate.LevelMin)
                return false;

            // Vérifier le niveau maximum (0 = pas de limite)
            if (questTemplate.LevelMax > 0 && character.Level > questTemplate.LevelMax)
                return false;

            // Vérifier le StartCriterion (ex: Qf=9658 = quête précédente terminée)
            if (questTemplate.StartCriterion != null && !questTemplate.StartCriterion.Eval(character))
                return false;

            return true;
        }

        private enum QuestLifecycleStage
        {
            Start,
            Progress,
            TurnIn,
            Post
        }

        #endregion
    }
}

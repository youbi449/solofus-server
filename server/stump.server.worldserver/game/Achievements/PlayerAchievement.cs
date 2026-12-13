using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Guilds;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Handlers.Achievements;
using Stump.Server.WorldServer.Handlers.Characters;
using Stump.DofusProtocol.Enums.Custom;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Challenges;
using Stump.Server.WorldServer.Game.Fights.Challenges.Custom;
using Stump.Server.WorldServer.Game.Quests;
using Stump.Server.WorldServer.Database.Items.Templates;

namespace Stump.Server.WorldServer.Game.Achievements
{
    public class PlayerAchievement
    {
        // FIELDS
        public delegate void AchievementCompleted(Character character, AchievementTemplate achievement);

        private readonly object m_lock = new object();
        private AchievementPointsCriterion m_achievementPointsCriterion;
        private CraftCountCriterion m_craftCountCriterion;
        private DecraftCountCriterion m_decraftCountCriterion;
        private ChallengeCountCriterion m_challengesCriterion;
        private ChallengeInDungeonCountCriterion m_challengesInDungeonCriterion;
        private QuestFinishedCountCriterion m_questFinishedCountCriterion;
        private BountyContractCountCriterion m_bountyContractCountCriterion;
        private BountyContractAreaCriterion m_bountyContractAreaCriterion;
        private BountyContractRegionCriterion m_bountyContractRegionCriterion;
        private BountyContractSubAreaCriterion m_bountyContractSubAreaCriterion;
        private BountyContractTypeCriterion m_bountyContractTypeCriterion;
        private BountyContractRarityCriterion m_bountyContractRarityCriterion;
        private BountyReputationRankCriterion m_bountyReputationRankCriterion;

        private List<AchievementTemplate> m_finishedAchievements;
        private Dictionary<uint, AchievementTemplate> m_finishedAchievementById;
        private Dictionary<string, AbstractCriterion> m_finishedCriterions;

        private LevelCriterion m_levelCriterion;
        private JobLevelCriterion m_jobLevelCriterion;
        private Dictionary<AbstractCriterion, int> m_runningCriterions;

        private List<DefaultChallenge> m_challs = new List<DefaultChallenge>();

        // CONSTRUCTORS
        public PlayerAchievement(Character character)
        {
            Owner = character;

            InitializeEvents();
        }

        // PROPERTIES
        public Character Owner { get; }

        public IReadOnlyList<AchievementTemplate> FinishedAchievements => m_finishedAchievements.AsReadOnly();

        public IReadOnlyList<PlayerAchievementReward> RewardAchievements => Owner.Record.AchievementRewards;

        // METHODS
        public void LoadAchievements()
        {
            m_finishedAchievements = new List<AchievementTemplate>();
            m_finishedAchievementById = new Dictionary<uint, AchievementTemplate>();
            m_finishedCriterions = new Dictionary<string, AbstractCriterion>();
            m_runningCriterions = new Dictionary<AbstractCriterion, int>();

            var cleanedInvalidReferences = false;
            foreach (var achievementId in Owner.Record.FinishedAchievements.ToArray())
            {
                var achievement = Singleton<AchievementManager>.Instance.TryGetAchievement(achievementId);
                if (achievement != null)
                {
                    AddFinishedAchievementReference(achievement);
                }
                else
                {
                    cleanedInvalidReferences |= RemoveOrphanAchievementReference(achievementId, false);
                }
            }
            foreach (var finishedAchievementObjective in Owner.Record.FinishedAchievementObjectives.ToArray())
            {
                var achievementObjective =
                    Singleton<AchievementManager>.Instance.TryGetAchievementObjective(finishedAchievementObjective);
                if (achievementObjective != null && !m_finishedCriterions.ContainsValue(achievementObjective.AbstractCriterion))
                {
                    m_finishedCriterions.Add(achievementObjective.Criterion, achievementObjective.AbstractCriterion);
                }
                else if (achievementObjective == null)
                {
                    Owner.Record.FinishedAchievementObjectives.Remove(finishedAchievementObjective);
                    cleanedInvalidReferences = true;
                }
            }
            var runningCriterions = Owner.Record.RunningAchievementObjectives;
            foreach (var runningAchievementObjective in runningCriterions.ToArray())
            {
                var achievementObjective =
                    Singleton<AchievementManager>.Instance.TryGetAchievementObjective(
                        (uint)runningAchievementObjective.Key);
                if (achievementObjective != null)
                {
                    m_runningCriterions.Add(achievementObjective.AbstractCriterion, runningAchievementObjective.Value);
                }
                else
                {
                    runningCriterions.Remove(runningAchievementObjective.Key);
                    cleanedInvalidReferences = true;
                }
            }
            if (cleanedInvalidReferences)
                Owner.Record.RunningAchievementObjectives = runningCriterions;

            foreach (var rewardableAchievement in Owner.Record.AchievementRewards.ToArray())
            {
                rewardableAchievement.Initialize(Owner);
                if (rewardableAchievement.RemoveMissingAchievements())
                    cleanedInvalidReferences = true;

                if (!rewardableAchievement.Any())
                {
                    Owner.Record.AchievementRewards.Remove(rewardableAchievement);
                    cleanedInvalidReferences = true;
                }
            }

            if (cleanedInvalidReferences)
                Owner.SaveLater();

            ManageCriterions();
            ReconcileFinishedAchievementsFromCriterions();
        }

        private void InitializeEvents()
        {
            Owner.ChangeSubArea += OnChangeSubArea;
            Owner.FightEnded += OnFightEnded;
            Owner.FightStarted += OnFightStarted;
            Owner.LevelChanged += OnLevelChanged;
            Owner.CraftItem += OnCraftItem;
            Owner.DecraftItem += OnDecraftItem;
            Owner.OnQuestFinished += OnQuestFinished;
            Owner.Inventory.ItemAdded += OnItemAdded;
        }

        private void OnItemAdded(ItemsCollection<BasePlayerItem> sender, BasePlayerItem item)
        {
            var criterion = AchievementManager.Instance.TryGetHaveItemCriterionByItemId(item.Template.Id);
            if (criterion == null)
                return;

            if (ContainsCriterion(criterion.Criterion))
                return;

            if (criterion.Eval(Owner))
                AddCriterion(criterion);
        }

        private void OnDecraftItem(ItemTemplate item, int runeQuantity)
        {
            var criterion = Singleton<AchievementManager>.Instance.IncrementableCriterion[typeof(DecraftCountCriterion)] as DecraftCountCriterion;
            while (criterion != null)
            {
                if (criterion.ItemId != item.Id || ContainsCriterion(criterion.Criterion))
                {
                    criterion = (DecraftCountCriterion)criterion.Next;
                    continue;
                }

                AddCriterion(criterion);
                criterion = (DecraftCountCriterion)criterion.Next;
            }
            ManageIncrementalCriterions(ref m_decraftCountCriterion);
        }

        private void OnQuestFinished(Character character, Quest quest)
        {
            var questCriterion = AchievementManager.Instance.TryGetQuestFinishedCriterionByQuestId(quest.Id);

            if (questCriterion == null)
                return;

            if (ContainsCriterion(questCriterion.Criterion))
                return;

            if (questCriterion.Eval(Owner))
                AddCriterion(questCriterion);

            ManageIncrementalCriterions(ref m_questFinishedCountCriterion);
        }

        public AchievementTemplate TryGetFinishedAchievement(short id)
        {
            AchievementTemplate achievement;
            return m_finishedAchievementById != null && m_finishedAchievementById.TryGetValue((uint)id, out achievement)
                ? achievement
                : null;
        }

        public bool RemoveOrphanAchievementReference(ushort achievementId, bool saveLater = true)
        {
            var removed = false;

            removed |= Owner.Record.FinishedAchievements.RemoveAll(id => id == achievementId) > 0;
            removed |= Owner.Record.AcceptedFinishedAchievements.RemoveAll(id => id == achievementId) > 0;
            removed |= Owner.Record.UnAcceptedAchievements.RemoveAll(id => id == achievementId) > 0;

            if (m_finishedAchievements != null)
                removed |= m_finishedAchievements.RemoveAll(achievement => achievement != null && achievement.Id == achievementId) > 0;

            if (m_finishedAchievementById != null)
                removed |= m_finishedAchievementById.Remove(achievementId);

            foreach (var rewardableAchievement in Owner.Record.AchievementRewards.ToArray())
            {
                removed |= rewardableAchievement.RemoveAchievementId(achievementId);
                if (!rewardableAchievement.Any())
                {
                    Owner.Record.AchievementRewards.Remove(rewardableAchievement);
                    removed = true;
                }
            }

            if (removed && saveLater)
                Owner.SaveLater();

            return removed;
        }

        public bool AchievementIsCompleted(uint achievementId)
        {
            return m_finishedAchievementById != null && m_finishedAchievementById.ContainsKey(achievementId);
        }

        private bool IsFinishedAchievement(AchievementTemplate achievement)
        {
            return achievement != null && AchievementIsCompleted(achievement.Id);
        }

        private bool AddFinishedAchievementReference(AchievementTemplate achievement)
        {
            if (achievement == null)
                return false;

            if (m_finishedAchievementById == null)
                m_finishedAchievementById = new Dictionary<uint, AchievementTemplate>();

            if (m_finishedAchievements == null)
                m_finishedAchievements = new List<AchievementTemplate>();

            if (m_finishedAchievementById.ContainsKey(achievement.Id))
                return false;

            m_finishedAchievementById.Add(achievement.Id, achievement);
            m_finishedAchievements.Add(achievement);
            return true;
        }

        public IEnumerable<Achievement> TryGetFinishedAchievements(AchievementCategoryRecord category)
        {
            if (category == null || category.Achievements == null)
                return Enumerable.Empty<Achievement>();

            var result = new List<Achievement>();
            foreach (var template in category.Achievements)
            {
                if (template != null && IsFinishedAchievement(template))
                    result.Add(template.GetAchievement(this));
            }

            return result;
        }

        public IEnumerable<Achievement> TryGetStartedAchievements(AchievementCategoryRecord category)
        {
            if (category == null || category.Achievements == null)
                return Enumerable.Empty<Achievement>();

            var result = new List<Achievement>();
            foreach (var template in category.Achievements)
            {
                if (template == null || IsFinishedAchievement(template))
                    continue;

                var achievement = template.GetAchievement(this);
                if (achievement.StartedObjectives != null &&
                    achievement.StartedObjectives.Any(objective => objective.Value > 0))
                {
                    result.Add(achievement);
                }
            }

            return result;
        }

        public void ReconcileBountyAchievements(bool notifyClient)
        {
            var snapshot = BountyContractCompletionService.LoadAchievementSnapshot(Owner.Id);
            ManageIncrementalCriterions(ref m_bountyContractCountCriterion,
                criterion => snapshot.Total > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyContractAreaCriterion,
                criterion => snapshot.CountByArea(criterion.AreaId) > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyContractRegionCriterion,
                criterion => snapshot.CountByAreas(criterion.AreaIds) > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyContractSubAreaCriterion,
                criterion => snapshot.CountBySubArea(criterion.SubAreaId) > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyContractTypeCriterion,
                criterion => criterion.ObjectiveTypes.Sum(snapshot.CountByObjectiveType) > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyContractRarityCriterion,
                criterion => snapshot.CountByMinimumRarity(criterion.MinRarityRank) > criterion.Threshold, notifyClient);
            ManageIncrementalCriterions(ref m_bountyReputationRankCriterion,
                criterion => snapshot.GetReputationRank(criterion.AreaId) > criterion.RankMinusOne, notifyClient);
            ReconcileFinishedAchievementsFromCriterions(notifyClient);
        }

        

        public void CompleteAchievement(AchievementTemplate achievement)
        {
            CompleteAchievement(achievement, true);
        }

        private void CompleteAchievement(AchievementTemplate achievement, bool notifyClient)
        {
            if (achievement == null)
                return;

            var completed = false;
            lock (m_lock)
            {
                if (IsFinishedAchievement(achievement))
                    return;

                var reward = Owner.Record.AchievementRewards.FirstOrDefault(entry => entry == (byte)Owner.Level);
                if (reward == null)
                {
                    reward = new PlayerAchievementReward(Owner, achievement);

                    if (!Owner.Record.AchievementRewards.Contains(reward))
                        Owner.Record.AchievementRewards.Add(reward);
                }
                else
                {
                    if (!reward.Contains(achievement))
                        reward.AddRewardableAchievement(achievement);
                }

                if (!Owner.Record.FinishedAchievements.Contains((ushort)achievement.Id))
                    Owner.Record.FinishedAchievements.Add((ushort)achievement.Id);

                Owner.Record.AchievementPoints += (int)achievement.Points;

                if (!Owner.Record.UnAcceptedAchievements.Contains((ushort)achievement.Id))
                    Owner.Record.UnAcceptedAchievements.Add((ushort)achievement.Id);

                AddFinishedAchievementReference(achievement);

                completed = true;
            }

            if (completed && notifyClient)
                AchievementHandler.SendAchievementFinishedMessage(Owner.Client, (ushort)achievement.Id, (ulong)Owner.Id, Owner.Level);

            if (completed)
                OnAchievementCompleted(achievement);
        }

        public void UnLockUnCompletedAchievement(AchievementTemplate achievement)
        {
            lock (m_lock)
            {
                var reward = Owner.Record.AchievementRewards.FirstOrDefault(entry => entry == (byte)Owner.Level);
                if (reward == null)
                {
                    reward = new PlayerAchievementReward(Owner, achievement);

                    if(!Owner.Record.AchievementRewards.Contains(reward))
                        Owner.Record.AchievementRewards.Add(reward);
                }
                else
                {
                    if(!reward.Contains(achievement))
                        reward.AddRewardableAchievement(achievement);
                }

                if(!Owner.Record.FinishedAchievements.Contains((ushort)achievement.Id))
                    Owner.Record.FinishedAchievements.Add((ushort)achievement.Id);

                if(!Owner.Record.UnAcceptedAchievements.Contains((ushort)achievement.Id))
                    Owner.Record.UnAcceptedAchievements.Add((ushort)achievement.Id);

                AddFinishedAchievementReference(achievement);
            }

            AchievementHandler.SendAchievementFinishedMessage(Owner.Client, (ushort)achievement.Id, (ulong)Owner.Id, Owner.Level);
        }

        public List<AchievementAchievedRewardable> GetRewardableAchievements()
        {
            var achievements = new List<AchievementAchievedRewardable>();
            foreach (var item in RewardAchievements)
            {
                achievements.AddRange(item.GetRewardableAchievements());
            }

            return achievements;
        }

        public int GetRunningCriterion(AbstractCriterion criterion)
        {
            return m_runningCriterions.ContainsKey(criterion) ? m_runningCriterions[criterion] : 0;
        }

        public bool RewardAchievement(AchievementTemplate achievement, out int experience, out int guildExperience)
        {
            bool result;
            PlayerAchievementReward reward = null;
            experience = 0;
            guildExperience = 0;

            if (achievement != null)
            {
                lock (m_lock)
                {
                    foreach (var item in Owner.Record.AchievementRewards)
                    {
                        if (item.Contains(achievement))
                        {
                            reward = item;
                            break;
                        }
                    }
                }

                result = reward != null && RewardAchievement(achievement, reward, out experience, out guildExperience);
            }
            else
            {
                result = false;
            }

            return result;
        }

        public bool RewardAchievement(AchievementTemplate achievement, PlayerAchievementReward owner, out int experience,
            out int guildExperience)
        {
            experience = 0;
            guildExperience = 0;
            if (!owner.Remove(achievement))
            {
                return false;
            }

            experience = achievement.GetExperienceReward(Owner.Client);
            if (experience > 0)
            {
                if (Owner.GuildMember != null && Owner.GuildMember.GivenPercent > 0)
                {
                    var guildXP = (int)(experience * (Owner.GuildMember.GivenPercent * 0.01));
                    var adjustedGuildExperience = (int)Owner.Guild.AdjustGivenExperience(Owner, guildXP);
                    adjustedGuildExperience = Math.Min(Guild.MaxGuildXP, adjustedGuildExperience);

                    experience = (int)(experience * (100.0 - Owner.GuildMember.GivenPercent) * 0.01);
                    if (adjustedGuildExperience > 0)
                    {
                        guildExperience = adjustedGuildExperience;
                    }
                }
            }
            if (experience < 0)
            {
                experience = 0;
            }

            var kamas = (ulong)achievement.GetKamasReward(Owner.Client);
            if (kamas > 0)
            {
                Owner.Inventory.AddKamas(kamas);
                Owner.Client.Character.SendServerMessage("Vous avez gagné "+ kamas +" kamas.");
            }

            foreach (var item in achievement.Rewards)
            {
                for (var i = 0; i < item.ItemsReward.Length; i++)
                {
                    var id = item.ItemsReward[i];
                    var quantity = item.ItemsQuantityReward[i];

                    var itemTemplate = Singleton<ItemManager>.Instance.TryGetTemplate((int)id);
                    if (itemTemplate != null)
                    {
                        var bountyTreasureEffects = GetBountyTreasureRewardEffects(achievement, (int)id);
                        if (bountyTreasureEffects.Count > 0)
                            Owner.Inventory.AddItem(itemTemplate, bountyTreasureEffects, (int)quantity);
                        else
                            Owner.Inventory.AddItem(itemTemplate, (int)quantity);
                    }
                }

                if(item.EmotesReward != null)
                {
                    foreach (var emoteId in item.EmotesReward)
                    {
                        Owner.Record.EmotesCSV = Owner.Record.EmotesCSV + "," + emoteId; //TODO Test
                        Owner.Client.Send(new EmoteAddMessage((byte)emoteId));
                    }
                }

                if(item.SpellsReward != null)
                {
                    foreach (var spellId in item.SpellsReward.Where(spellId => !Owner.Spells.HasSpell((int)spellId)))
                    {
                        Owner.Spells.LearnSpell((int)spellId);
                    }
                }                

                if(item.TitlesReward!= null)
                {
                    foreach (var titleId in item.TitlesReward.Where(titleId => !Owner.HasTitle((short)titleId)))
                    {
                        Owner.AddTitle((short)titleId);
                    }
                }                

                if(item.OrnamentsReward != null)
                {
                    foreach (var ornamentId in item.OrnamentsReward.Where(ornamentId => !Owner.HasOrnament((short)ornamentId)))
                    {
                        Owner.AddOrnament((short)ornamentId);
                    }
                }
            }
            // TODO : items

            if (!owner.Any())
            {
                Owner.Record.AchievementRewards.Remove(owner);
            }

            if (Owner.Record.UnAcceptedAchievements.Contains((ushort)achievement.Id))
                Owner.Record.UnAcceptedAchievements.Remove((ushort)achievement.Id);

            Owner.RefreshStats();

            return true;
        }

        private static List<EffectBase> GetBountyTreasureRewardEffects(AchievementTemplate achievement, int itemId)
        {
            if (!IsBountyTreasureItem(itemId))
                return new List<EffectBase>();

            var areaId = BountyTreasureMetadata.TryGetSingleAreaIdFromCriteria(
                achievement.Objectives.Select(objective => objective.Criterion));

            return areaId.HasValue
                ? BountyTreasureMetadata.BuildAreaEffects(areaId.Value)
                : new List<EffectBase>();
        }

        private static bool IsBountyTreasureItem(int itemId)
        {
            return itemId == 31701 || itemId == 31702 || itemId == 31703 || itemId == 31704;
        }

        public void RewardAllAchievements(Action<AchievementTemplate, bool> action)
        {
            var totalExperience = 0;
            var totalGuildExperience = 0;
            lock (m_lock)
            {
                while (RewardAchievements.Count > 0)
                {
                    var achievementReward = RewardAchievements[0];
                    while (achievementReward.RewardAchievements.Count > 0)
                    {
                        var achievement = achievementReward.RewardAchievements[0];

                        int guildExperience;
                        int experience;
                        action(achievement,
                            RewardAchievement(achievement, achievementReward, out experience, out guildExperience));
                        totalExperience += experience;
                        totalGuildExperience += guildExperience;
                    }
                }
            }

            if (totalExperience > 0)
            {
                Owner.AddExperience(totalExperience);
            }
            else
            {
                totalExperience = 0;
            }

            if (Owner.GuildMember != null && totalGuildExperience > 0)
            {
                Owner.GuildMember.AddXP(totalGuildExperience);
            }
            else
            {
                totalGuildExperience = 0;
            }

            CharacterHandler.SendCharacterExperienceGainMessage(Owner.Client, (ulong)totalExperience, 0L,
                (ulong)totalGuildExperience, 0L);
        }

        #region Handlers

        private void OnFightEnded(Character character, CharacterFighter fighter)
        {
            if (fighter.Fight.FightType == FightTypeEnum.FIGHT_TYPE_PvM)
            {
                if (fighter.HasWin())
                {
                    if (fighter.Fight.Map.IsDungeon())
                    {
                        // KILL BOSS
                        foreach (var criterion in fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>().Select(item => Singleton<AchievementManager>.Instance.TryGetCriterionByBoss(item.Monster.Template)).Where(criterion => criterion != null))
                        {
                            if (m_runningCriterions.ContainsKey(criterion))
                                m_runningCriterions[criterion]++;
                            else
                                m_runningCriterions.Add(criterion, 1);

                            if (ContainsCriterion(criterion.Criterion)) continue;
                            if (criterion.Eval(Owner))
                                AddCriterion(criterion);
                        }

                        // IDOLS
                        foreach (var criterion in fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>().Select(item => Singleton<AchievementManager>.Instance.TryGetIdolsScoreCriterionByMonster(item.Monster.Template)).Where(criterion => criterion != null))
                        {
                            if (ContainsCriterion(criterion.Criterion)) continue;
                            if (criterion.Eval(Owner))
                                AddCriterion(criterion);
                        }

                        // KILL BOSS WITH CHALL
                        foreach (var challenges in fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>(x => x.Monster.Template.IsBoss).Select(item => Singleton<AchievementManager>.Instance.TryGetCriterionsByBossWithChallenge(item.Monster.Template)).Where(criterion => criterion != null))
                        {
                            foreach (var challenge in challenges)
                            {
                                if (m_challs.FirstOrDefault(x => x.Id == challenge.ChallIdentifier) == null)
                                    continue;

                                if (m_challs.FirstOrDefault(x => x.Id == challenge.ChallIdentifier).Status == ChallengeStatusEnum.SUCCESS)
                                {
                                    if (m_runningCriterions.ContainsKey(challenge))
                                        m_runningCriterions[challenge]++;
                                    else
                                        m_runningCriterions.Add(challenge, 1);

                                    if (ContainsCriterion(challenge.Criterion)) continue;
                                    if (challenge.Eval(Owner))
                                        AddCriterion(challenge);
                                }
                            }
                        }
                    }

                    //KILL MONSTER WITH CHALL
                    if(fighter.Fight.Challenges.FirstOrDefault(x => x.Status == ChallengeStatusEnum.SUCCESS) != null)
                    {
                        foreach (var criterion in fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>().Select(item => Singleton<AchievementManager>.Instance.TryGetCriterionByMonster(item.Monster.Template)).Where(criterion => criterion != null))
                        {
                            if (m_runningCriterions.ContainsKey(criterion))
                                m_runningCriterions[criterion]++;
                            else
                                m_runningCriterions.Add(criterion, 1);

                            if (ContainsCriterion(criterion.Criterion)) continue;
                            if (criterion.Eval(Owner))
                                AddCriterion(criterion);
                        }
                    }

                    //CHALL COUNT
                    var teamLevel = 0;
                    foreach (var fighterr in fighter.Team.Fighters)
                    {
                        if (fighterr.Level > 200)
                            teamLevel += 200;
                        else
                            teamLevel += fighterr.Level;
                    }

                    var opposedTeamLevel = 0;
                    foreach (var fighterr in fighter.OpposedTeam.Fighters)
                        opposedTeamLevel += fighterr.Level;

                    if (teamLevel <= opposedTeamLevel)
                    {
                        var challCount = fighter.Fight.Challenges.Where(x => x.Status == DofusProtocol.Enums.Custom.ChallengeStatusEnum.SUCCESS).Count();
                        if (fighter.Fight.Map.IsDungeon())
                        {
                            character.ChallengesInDungeonCount += challCount;

                            if (character.ChallengesInDungeonCount > 10000)
                                character.ChallengesInDungeonCount = 10000;
                        }
                        else
                        {
                            character.ChallengesCount += challCount;

                            if (character.ChallengesCount > 10000)
                                character.ChallengesCount = 10000;
                        }
                    }

                    ManageIncrementalCriterions(ref m_challengesCriterion);
                    ManageIncrementalCriterions(ref m_challengesInDungeonCriterion);
                }
            }

            m_challs.Clear();
        }

        private void OnFightStarted(Character character, CharacterFighter fighter)
        {
            if (!FightConfiguration.EnableFightChallenges)
                return;

            //Challs
            if (fighter.Fight.Map.IsDungeon())
            {
                foreach (var challenges in fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>(x => x.Monster.Template.IsBoss).Select(item => Singleton<AchievementManager>.Instance.TryGetCriterionsByBossWithChallenge(item.Monster.Template)).Where(criterion => criterion != null))
                {
                    foreach(var challenge in challenges)
                    {
                        var chall = ChallengeManager.Instance.GetChallenge(challenge.ChallIdentifier, fighter.Fight);

                        if (chall == null)
                            continue;

                        m_challs.Add(chall);

                        chall.Initialize();
                        
                        if (chall is VolunteerChallenge || chall is ReprieveChallenge)
                            chall.Target = fighter.Fight.DefendersTeam.GetAllFighters<MonsterFighter>(x => x.Monster.Template.Id == challenge.GetMonsterIdByChallId(challenge.ChallIdentifier)).FirstOrDefault();
                    }
                }
            }
        }

        private void OnChangeSubArea(RolePlayActor actor, SubArea subArea)
        {
            var achievement = subArea.Record.Achievement;
            lock (m_lock)
            {
                if (achievement != null)
                {
                    if (!IsFinishedAchievement(achievement))
                    {
                        CompleteAchievement(achievement);
                    }
                }
            }
            //if (actor is Character && (actor as Character).LastMap != null && (actor as Character).LastMap.SubArea != subArea)
            //{
            //   if(World.Instance.GetCharacters(x => x.SubArea == actor.LastMap.SubArea).Where(x=> x.Guild.Alliance == (actor as Character).Guild.Alliance).Count() == 0)
            //   {
            //       subArea.AlliancesInZone.Remove((actor as Character).Guild.Alliance);
            //   }
            //}
            //if (actor is Character && !subArea.AlliancesInZone.Contains((actor as Character).Guild.Alliance))
            //{
            //   subArea.AlliancesInZone.Add((actor as Character).Guild.Alliance);
            //}
        }

        private void OnLevelChanged(Character character, ushort currentLevel, int difference)
        {
            if (difference > 0)
            {
                ManageIncrementalCriterions(ref m_levelCriterion);
            }
        }
        
        private void OnCraftItem(BasePlayerItem item, int quantity)
        {
            ManageIncrementalCriterions(ref m_craftCountCriterion);
            ManageIncrementalCriterions(ref m_jobLevelCriterion);
        }

        private void OnAchievementCompleted(AchievementTemplate achievement)
        {
            var achievementCriterion = Singleton<AchievementManager>.Instance.TryGetAchievementCriterion(achievement);
            if (achievementCriterion != null)
            {
                AddCriterion(achievementCriterion);
            }
        }

        private void ManageCriterions()
        {
            m_levelCriterion = Singleton<AchievementManager>.Instance.MinLevelCriterion;
            m_achievementPointsCriterion = Singleton<AchievementManager>.Instance.MinAchievementPointsCriterion;
            m_craftCountCriterion = Singleton<AchievementManager>.Instance.CraftCountCriterion;
            m_decraftCountCriterion = Singleton<AchievementManager>.Instance.DecraftCountCriterion;
            m_challengesCriterion = Singleton<AchievementManager>.Instance.ChallengeCountCriterion;
            m_challengesInDungeonCriterion = Singleton<AchievementManager>.Instance.ChallengeInDungeonCountCriterion;
            m_jobLevelCriterion = Singleton<AchievementManager>.Instance.MinJobLevelCriterion;
            m_questFinishedCountCriterion = Singleton<AchievementManager>.Instance.QuestFinishedCountCriterion;
            m_bountyContractCountCriterion = Singleton<AchievementManager>.Instance.BountyContractCountCriterion;
            m_bountyContractAreaCriterion = Singleton<AchievementManager>.Instance.BountyContractAreaCriterion;
            m_bountyContractRegionCriterion = Singleton<AchievementManager>.Instance.BountyContractRegionCriterion;
            m_bountyContractSubAreaCriterion = Singleton<AchievementManager>.Instance.BountyContractSubAreaCriterion;
            m_bountyContractTypeCriterion = Singleton<AchievementManager>.Instance.BountyContractTypeCriterion;
            m_bountyContractRarityCriterion = Singleton<AchievementManager>.Instance.BountyContractRarityCriterion;
            m_bountyReputationRankCriterion = Singleton<AchievementManager>.Instance.BountyReputationRankCriterion;

            ManageIncrementalCriterions(ref m_levelCriterion);
            ManageIncrementalCriterions(ref m_challengesCriterion);
            ManageIncrementalCriterions(ref m_challengesInDungeonCriterion);
            ManageIncrementalCriterions(ref m_achievementPointsCriterion);
            ManageIncrementalCriterions(ref m_craftCountCriterion);
            ManageIncrementalCriterions(ref m_decraftCountCriterion);
            ManageIncrementalCriterions(ref m_jobLevelCriterion);
            ManageIncrementalCriterions(ref m_questFinishedCountCriterion);
            ManageIncrementalCriterions(ref m_bountyContractCountCriterion);
            ManageIncrementalCriterions(ref m_bountyContractAreaCriterion);
            ManageIncrementalCriterions(ref m_bountyContractRegionCriterion);
            ManageIncrementalCriterions(ref m_bountyContractSubAreaCriterion);
            ManageIncrementalCriterions(ref m_bountyContractTypeCriterion);
            ManageIncrementalCriterions(ref m_bountyContractRarityCriterion);
            ManageIncrementalCriterions(ref m_bountyReputationRankCriterion);

            //QUEST
            foreach(var quest in Owner.Quests.Where(x => x.Finished))
            {
                OnQuestFinished(Owner, quest);
            }
        }

        private void ReconcileFinishedAchievementsFromCriterions()
        {
            ReconcileFinishedAchievementsFromCriterions(false);
        }

        private void ReconcileFinishedAchievementsFromCriterions(bool notifyClient)
        {
            var reconciled = false;
            foreach (var achievement in Singleton<AchievementManager>.Instance.GetAchievementTemplates())
            {
                if (achievement == null || achievement.Objectives == null || achievement.Objectives.Length == 0)
                    continue;

                if (IsFinishedAchievement(achievement))
                    continue;

                if (!achievement.Objectives.All(entry =>
                    entry != null &&
                    !string.IsNullOrEmpty(entry.Criterion) &&
                    m_finishedCriterions.ContainsKey(entry.Criterion)))
                    continue;

                CompleteAchievement(achievement, notifyClient);
                reconciled = true;
            }

            if (reconciled)
                Owner.SaveLater();
        }

        public void OnBountyContractCompleted()
        {
            ReconcileBountyAchievements(true);
        }

        private void ManageIncrementalCriterions<T>(ref T criterion, bool notifyClient = true)
            where T : AbstractCriterion
        {
            // Check if the criterion type exists in the dictionary before accessing
            if (!Singleton<AchievementManager>.Instance.IncrementableCriterion.TryGetValue(typeof(T), out var baseCriterion))
            {
                criterion = null;
                return;
            }
            
            criterion = baseCriterion as T;
            while (criterion != null)
            {
                if (criterion.Eval(Owner))
                {
                    if (!ContainsCriterion(criterion.Criterion))
                    {
                        AddCriterion(criterion, notifyClient);
                    }
                }

                criterion = (T)criterion.Next;
            }
        }

        #endregion

        #region Criterions manager

        public void AddCriterion(AbstractCriterion criterion)
        {
            AddCriterion(criterion, true);
        }

        private void ManageIncrementalCriterions<T>(ref T criterion, Func<T, bool> evaluate, bool notifyClient)
            where T : AbstractCriterion
        {
            if (!Singleton<AchievementManager>.Instance.IncrementableCriterion.TryGetValue(typeof(T), out var baseCriterion))
            {
                criterion = null;
                return;
            }

            criterion = baseCriterion as T;
            while (criterion != null)
            {
                if (evaluate(criterion) && !ContainsCriterion(criterion.Criterion))
                    AddCriterion(criterion, notifyClient);

                criterion = (T)criterion.Next;
            }
        }

        private void AddCriterion(AbstractCriterion criterion, bool notifyClient)
        {
            if (!m_finishedCriterions.ContainsKey(criterion.Criterion)) // esto es igual a decir no exite
            {
                m_finishedCriterions.Add(criterion.Criterion, criterion);

                foreach (var item in criterion.UsefullFor.Where(item => item.Objectives.All(entry => m_finishedCriterions.ContainsKey(entry.Criterion))))
                {
                    CompleteAchievement(item, notifyClient);
                }

                if(!string.IsNullOrEmpty(Convert.ToString(criterion.DefaultObjective.Id)) && !Owner.Record.FinishedAchievementObjectives.Contains(criterion.DefaultObjective.Id))
                    Owner.Record.FinishedAchievementObjectives.Add(criterion.DefaultObjective.Id);
            }
        }

        public bool ContainsCriterion(string criterion)
        {
            return m_finishedCriterions.ContainsKey(criterion);
        }

        #endregion
    }
}

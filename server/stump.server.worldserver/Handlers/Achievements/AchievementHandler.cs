using System.Collections.Generic;
using System;
using System.Diagnostics;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Achievements;
using Stump.Server.WorldServer.Handlers.Characters;
using System.Linq;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Achievements.Criterions;
using NLog;

namespace Stump.Server.WorldServer.Handlers.Achievements
{
    public class AchievementHandler : WorldHandlerContainer
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private AchievementHandler()
        {
        }

        [WorldHandler(AchievementDetailedListRequestMessage.Id)]
        public static void HandleAchievementDetailedListRequestMessage(WorldClient client,
            AchievementDetailedListRequestMessage message)
        {
            var stopwatch = Stopwatch.StartNew();
            var category = Singleton<AchievementManager>.Instance.TryGetAchievementCategory((uint)message.CategoryId);
            if (category != null)
                SendAchievementDetailedListMessage(client, category);

            stopwatch.Stop();
            if (stopwatch.ElapsedMilliseconds >= 50)
            {
                logger.Warn(
                    "[AchievementDetailedList] Slow response category={0} bounty={1} templates={2} character={3} elapsed={4}ms",
                    message.CategoryId,
                    category != null && IsBountyAchievementCategory(category.Id),
                    category?.Achievements?.Length ?? 0,
                    client?.Character?.Id ?? 0,
                    stopwatch.ElapsedMilliseconds);
            }
            else
            {
                logger.Info(
                    "[AchievementDetailedList] Response category={0} bounty={1} templates={2} character={3} elapsed={4}ms",
                    message.CategoryId,
                    category != null && IsBountyAchievementCategory(category.Id),
                    category?.Achievements?.Length ?? 0,
                    client?.Character?.Id ?? 0,
                    stopwatch.ElapsedMilliseconds);
            }
        }

        [WorldHandler(AchievementDetailsRequestMessage.Id)]
        public static void HandleAchievementDetailsRequestMessage(WorldClient client,
            AchievementDetailsRequestMessage message)
        {
            var template = Singleton<AchievementManager>.Instance.TryGetAchievement((uint)message.AchievementId);
            if (template != null)
            {
                SendAchievementDetailsMessage(client, IsBountyAchievementCategory(template.CategoryId)
                    ? BuildBountyAchievement(client, template)
                    : template.GetAchievement(client.Character.Achievement));
            }
        }

        [WorldHandler(AchievementRewardRequestMessage.Id)]
        public static void HandleAchievementRewardRequestMessage(WorldClient client,
            AchievementRewardRequestMessage message)
        {
            // Handle "Accept All" (-1)
            if (message.AchievementId == -1)
            {
                HandleAcceptAllAchievements(client);
                return;
            }

            if (message.AchievementId > 0)
            {
                int experience;
                int guildExperience;
                string failureReason;

                if (TryRewardAchievement(client, message.AchievementId, out experience, out guildExperience, out failureReason))
                {
                    SendAchievementRewardSuccessMessage(client, message.AchievementId);

                    if (experience > 0)
                        client.Character.AddExperience(experience);
                    else
                        experience = 0;

                    if (client.Character.GuildMember != null && guildExperience > 0)
                        client.Character.GuildMember.AddXP(guildExperience);
                    else
                        guildExperience = 0;

                    CharacterHandler.SendCharacterExperienceGainMessage(client, (ulong)experience, 0L,
                        (ulong)guildExperience, 0L);

                    client.Character.SaveLater();
                }
                else
                {
                    SendAchievementRewardErrorMessage(client, message.AchievementId, failureReason);
                }
            }
        }

        private static void HandleAcceptAllAchievements(WorldClient client)
        {
            // Get only unaccepted achievements to avoid processing already accepted ones
            var unacceptedIds = client.Character.Record.UnAcceptedAchievements.ToList();
            if (unacceptedIds.Count == 0)
                return;

            var totalExperience = 0;
            var totalGuildExperience = 0;
            var rewardedIds = new List<short>();

            foreach (var achievementId in unacceptedIds)
            {
                var achievement = client.Character.Achievement.TryGetFinishedAchievement((short)achievementId);
                if (achievement == null)
                {
                    var templateExists = Singleton<AchievementManager>.Instance.TryGetAchievement((uint)achievementId) != null;
                    if (!templateExists && achievementId > 0)
                        client.Character.Achievement.RemoveOrphanAchievementReference((ushort)achievementId);

                    continue;
                }

                EnsureRewardableAchievementConsistency(client, achievement);

                int experience;
                int guildExperience;
                if (client.Character.Achievement.RewardAchievement(achievement, out experience, out guildExperience))
                {
                    rewardedIds.Add((short)achievement.Id);
                    totalExperience += experience;
                    totalGuildExperience += guildExperience;

                    if (client.Character.Record.UnAcceptedAchievements.Contains((ushort)achievement.Id))
                        client.Character.Record.UnAcceptedAchievements.Remove((ushort)achievement.Id);
                }
            }

            // Send success messages for each rewarded achievement
            // The client expects one message per achievement to update its UI
            foreach (var achievementId in rewardedIds)
            {
                SendAchievementRewardSuccessMessage(client, achievementId);
            }

            // Send total experience gained once at the end
            if (totalExperience > 0)
                client.Character.AddExperience(totalExperience);

            if (client.Character.GuildMember != null && totalGuildExperience > 0)
                client.Character.GuildMember.AddXP(totalGuildExperience);

            if (totalExperience > 0 || totalGuildExperience > 0)
            {
                CharacterHandler.SendCharacterExperienceGainMessage(client,
                    (ulong)System.Math.Max(0, totalExperience), 0L,
                    (ulong)System.Math.Max(0, totalGuildExperience), 0L);
            }

            if (rewardedIds.Count > 0)
                client.Character.SaveLater();
        }

        private static bool TryRewardAchievement(WorldClient client, short achievementId, out int experience,
            out int guildExperience, out string failureReason)
        {
            experience = 0;
            guildExperience = 0;
            failureReason = null;

            var achievement = client.Character.Achievement.TryGetFinishedAchievement(achievementId);
            if (achievement == null)
            {
                var templateExists = Singleton<AchievementManager>.Instance.TryGetAchievement((uint)achievementId) != null;
                if (!templateExists && achievementId > 0 &&
                    client.Character.Achievement.RemoveOrphanAchievementReference((ushort)achievementId))
                {
                    failureReason = "Succes orphelin nettoye. Relog pour rafraichir l'interface.";
                    return false;
                }

                failureReason = "Succes introuvable ou non termine.";
                return false;
            }

            if (!client.Character.Record.UnAcceptedAchievements.Contains((ushort)achievement.Id))
            {
                failureReason = "Recompense deja recuperee.";
                return false;
            }

            if (!EnsureRewardableAchievementConsistency(client, achievement))
            {
                failureReason = "Recompense indisponible dans les donnees du personnage.";
                return false;
            }

            if (!client.Character.Achievement.RewardAchievement(achievement, out experience, out guildExperience))
            {
                failureReason = "Echec interne lors de l'attribution de la recompense.";
                return false;
            }

            return true;
        }

        private static bool EnsureRewardableAchievementConsistency(WorldClient client, AchievementTemplate achievement)
        {
            if (client.Character.Record.AchievementRewards.Any(entry => entry.Contains(achievement)))
                return true;

            logger.Warn(
                "Achievement desync detected for character {0}, achievement {1}: present in UnAcceptedAchievements but missing from AchievementRewards. Auto-repairing.",
                client.Character?.Id,
                achievement.Id);

            var rewardBucket = client.Character.Record.AchievementRewards
                .FirstOrDefault(entry => entry == (byte)client.Character.Level);

            if (rewardBucket == null)
            {
                rewardBucket = new PlayerAchievementReward(client.Character, achievement);
                client.Character.Record.AchievementRewards.Add(rewardBucket);
                return true;
            }

            if (!rewardBucket.Contains(achievement))
                rewardBucket.AddRewardableAchievement(achievement);

            return true;
        }

        public static void SendAchievementListMessage(IPacketReceiver client,
            IEnumerable<ushort> finishedAchievementsIds, ulong charId, IEnumerable<ushort> unacceptedAchievementsIds = null, ushort characterLevel = 200)
        {
            var AchievementsAchieved = new List<AchievementAchieved>();
            var unacceptedSet = unacceptedAchievementsIds != null
                ? new HashSet<ushort>(unacceptedAchievementsIds)
                : new HashSet<ushort>();

            foreach (var finishedAchievementId in finishedAchievementsIds)
            {
                // If achievement is unaccepted (rewardable), send as AchievementAchievedRewardable
                if (unacceptedSet.Contains(finishedAchievementId))
                {
                    AchievementsAchieved.Add(new AchievementAchievedRewardable(finishedAchievementId, charId, characterLevel));
                }
                else
                {
                    AchievementsAchieved.Add(new AchievementAchieved(finishedAchievementId, charId));
                }
            }

            client.Send(new AchievementListMessage(AchievementsAchieved.ToArray()));
        }

        public static void SendAchievementDetailedListMessage(IPacketReceiver client,
            IEnumerable<Achievement> startedAchievements, IEnumerable<Achievement> finishedAchievements)
        {
            client.Send(new AchievementDetailedListMessage(startedAchievements.ToArray(), finishedAchievements.ToArray()));
        }

        private static void SendAchievementDetailedListMessage(WorldClient client, AchievementCategoryRecord category)
        {
            if (IsBountyAchievementCategory(category.Id))
            {
                SendBountyAchievementDetailedListMessage(client, category);
                return;
            }

            client.Send(new AchievementDetailedListMessage(
                client.Character.Achievement.TryGetStartedAchievements(category).ToArray(),
                client.Character.Achievement.TryGetFinishedAchievements(category).ToArray()));
        }

        private static void SendBountyAchievementDetailedListMessage(WorldClient client, AchievementCategoryRecord category)
        {
            var snapshot = client.BountyAchievementProgressSnapshot ?? BountyAchievementProgressSnapshot.Empty;
            client.Send(BuildBountyAchievementDetailedListMessage(category, snapshot));
        }

        internal static AchievementDetailedListMessage BuildBountyAchievementDetailedListMessage(
            AchievementCategoryRecord category,
            BountyAchievementProgressSnapshot snapshot)
        {
            var startedAchievements = new List<Achievement>();
            var finishedAchievements = new List<Achievement>();
            foreach (var template in category.Achievements.Where(entry => entry != null))
            {
                var achievement = BuildBountyAchievement(template, snapshot);
                if (IsAchievementFinished(achievement))
                    finishedAchievements.Add(achievement);
                else
                    startedAchievements.Add(achievement);
            }

            return new AchievementDetailedListMessage(startedAchievements.ToArray(), finishedAchievements.ToArray());
        }

        private static Achievement BuildBountyAchievement(WorldClient client, AchievementTemplate template)
        {
            return BuildBountyAchievement(template,
                client?.BountyAchievementProgressSnapshot ?? BountyAchievementProgressSnapshot.Empty);
        }

        private static Achievement BuildBountyAchievement(AchievementTemplate template, BountyAchievementProgressSnapshot snapshot)
        {
            if (template?.Objectives == null)
                return new Achievement(0, new AchievementObjective[0], new AchievementStartedObjective[0]);

            var finishedObjectives = new List<AchievementObjective>();
            var startedObjectives = new List<AchievementStartedObjective>();

            foreach (var objective in template.Objectives.Where(entry => entry != null))
            {
                var criterion = objective.AbstractCriterion;
                var maxValue = criterion?.MaxValue ?? (ushort)1;
                var value = criterion != null
                    ? GetBountyCriterionPlayerValue(snapshot, criterion, maxValue)
                    : (ushort)0;

                if (criterion != null && value >= maxValue)
                    finishedObjectives.Add(new AchievementObjective(objective.Id, maxValue));
                else
                    startedObjectives.Add(new AchievementStartedObjective(objective.Id, maxValue, value));
            }

            return new Achievement((ushort)template.Id, finishedObjectives.ToArray(), startedObjectives.ToArray());
        }

        private static ushort GetBountyCriterionPlayerValue(BountyAchievementProgressSnapshot snapshot, AbstractCriterion criterion, ushort maxValue)
        {
            if (snapshot == null || criterion == null)
                return 0;

            int value;
            var totalCriterion = criterion as BountyContractCountCriterion;
            if (totalCriterion != null)
                value = snapshot.Total;
            else
            {
                var areaCriterion = criterion as BountyContractAreaCriterion;
                if (areaCriterion != null)
                    value = snapshot.CountByArea(areaCriterion.AreaId);
                else
                {
                    var regionCriterion = criterion as BountyContractRegionCriterion;
                    if (regionCriterion != null)
                        value = snapshot.CountByAreas(regionCriterion.AreaIds);
                    else
                    {
                        var subAreaCriterion = criterion as BountyContractSubAreaCriterion;
                        if (subAreaCriterion != null)
                            value = snapshot.CountBySubArea(subAreaCriterion.SubAreaId);
                        else
                        {
                            var typeCriterion = criterion as BountyContractTypeCriterion;
                            if (typeCriterion != null)
                                value = snapshot.CountByObjectiveType(typeCriterion.ObjectiveType);
                            else
                            {
                                var rarityCriterion = criterion as BountyContractRarityCriterion;
                                if (rarityCriterion != null)
                                    value = snapshot.CountByMinimumRarity(rarityCriterion.MinRarityRank);
                                else
                                {
                                    var reputationCriterion = criterion as BountyReputationRankCriterion;
                                    value = reputationCriterion != null
                                        ? snapshot.GetRank(reputationCriterion.AreaId)
                                        : 0;
                                }
                            }
                        }
                    }
                }
            }

            return (ushort)Math.Min(maxValue, Math.Max(0, value));
        }

        private static bool IsAchievementFinished(Achievement achievement)
        {
            if (achievement == null)
                return false;

            return achievement.FinishedObjective != null
                && achievement.FinishedObjective.Length > 0
                && (achievement.StartedObjectives == null || achievement.StartedObjectives.Length == 0);
        }

        public static void SendAchievementDetailsMessage(IPacketReceiver client, Achievement achievement)
        {
            client.Send(new AchievementDetailsMessage(achievement));
        }

        public static void SendAchievementFinishedMessage(IPacketReceiver client, ushort id, ulong charId, ushort finishedLevel)
        {
            if (finishedLevel > 200)
                finishedLevel = 200;
            client.Send(new AchievementFinishedMessage(new AchievementAchievedRewardable(id, charId, finishedLevel)));
        }

        public static void SendAchievementRewardSuccessMessage(IPacketReceiver client, short achievementId)
        {
            client.Send(new AchievementRewardSuccessMessage(achievementId));
        }

        public static void SendAchievementRewardErrorMessage(IPacketReceiver client, short achievementId)
        {
            client.Send(new AchievementRewardErrorMessage(achievementId));
        }

        public static void SendAchievementRewardErrorMessage(WorldClient client, short achievementId, string reason)
        {
            SendAchievementRewardErrorMessage((IPacketReceiver)client, achievementId);

            if (!string.IsNullOrWhiteSpace(reason))
            {
                client.Character.SendServerMessage($"Echec validation succes #{achievementId}: {reason}");
                logger.Warn("Achievement reward failed for character {0}, achievement {1}: {2}",
                    client.Character?.Id, achievementId, reason);
            }
        }

        public static void SendInitialAchievementOverlay(WorldClient client)
        {
            // Achievement static data is synchronized through client D2O/D2I files.
        }

        private static bool IsBountyAchievementCategory(uint categoryId)
        {
            return BountyAchievementConstants.IsBountyCategory(categoryId);
        }
    }
}

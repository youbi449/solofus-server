using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Services;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.Core.Threading;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Handlers.Context.RolePlay
{
    public partial class ContextRoleplayHandler
    {
        private const int FollowAllQuestObjectives = -1;
        private static readonly object FollowedQuestTableLock = new object();
        private static bool FollowedQuestTableEnsured;

        private static T ExecuteDb<T>(Func<T> func)
        {
            return WorldServerDbExecutor.Execute(WorldServer.Instance?.IOTaskPool, func);
        }

        private static void ExecuteDb(Action action)
        {
            WorldServerDbExecutor.Execute(WorldServer.Instance?.IOTaskPool, action);
        }

        /// <summary>
        /// Generates a fingerprint string for a quest's current state.
        /// Format: "stepId|obj1Id:completion:status,obj2Id:completion:status,..."
        /// Used to detect if quest state has changed since last overlay send.
        /// </summary>
        private static string GenerateQuestFingerprint(Game.Quests.Quest quest)
        {
            if (quest == null || quest.CurrentStep == null)
                return string.Empty;

            var stepId = quest.CurrentStep.Id;
            var objectives = quest.CurrentStep.Objectives;

            if (objectives == null || objectives.Count == 0)
                return $"{stepId}|";

            var objParts = objectives
                .OrderBy(o => o.Template?.Id ?? 0)
                .Select(o =>
                {
                    var objId = o.Template?.Id ?? 0;
                    var completion = o.Completion();
                    var finished = o.Finished ? 1 : 0;
                    return $"{objId}:{completion}:{finished}";
                });

            return $"{stepId}|{string.Join(",", objParts)}";
        }

        /// <summary>
        /// Checks if quest overlay needs to be resent based on fingerprint comparison.
        /// Returns true if overlay should be sent (new quest or state changed).
        /// </summary>
        private static bool ShouldSendQuestOverlay(WorldClient client, Game.Quests.Quest quest)
        {
            if (client == null || quest == null)
                return false;

            var currentFingerprint = GenerateQuestFingerprint(quest);
            string cachedFingerprint;

            if (client.QuestOverlayFingerprints.TryGetValue(quest.Id, out cachedFingerprint))
            {
                if (string.Equals(cachedFingerprint, currentFingerprint, System.StringComparison.Ordinal))
                {
                    // Fingerprint matches - no change, skip overlay
                    return false;
                }
            }

            // Update cache with new fingerprint
            client.QuestOverlayFingerprints[quest.Id] = currentFingerprint;
            return true;
        }

        private static void EnsureFollowedQuestTable()
        {
            if (FollowedQuestTableEnsured)
                return;

            ExecuteDb(() =>
            {
                lock (FollowedQuestTableLock)
                {
                    if (FollowedQuestTableEnsured)
                        return;

                    var database = WorldServer.Instance.DBAccessor.Database;

                    database.Execute(@"
CREATE TABLE IF NOT EXISTS `characters_followed_quests` (
  `Id` INT NOT NULL AUTO_INCREMENT,
  `OwnerId` INT NOT NULL,
  `QuestId` INT NOT NULL,
  `ObjectiveId` INT NOT NULL DEFAULT -1,
  `SortIndex` INT NOT NULL DEFAULT 0,
  `IsNew` TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_characters_followed_quests_owner_quest` (`OwnerId`, `QuestId`),
  KEY `idx_characters_followed_quests_owner_sort` (`OwnerId`, `SortIndex`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8;");

                    var hasIsNew = database.ExecuteScalar<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'characters_followed_quests'
  AND COLUMN_NAME = 'IsNew';") > 0;

                    if (!hasIsNew)
                        database.Execute("ALTER TABLE `characters_followed_quests` ADD COLUMN `IsNew` TINYINT(1) NOT NULL DEFAULT 0");
                    else
                        database.Execute("ALTER TABLE `characters_followed_quests` MODIFY COLUMN `IsNew` TINYINT(1) NOT NULL DEFAULT 0");

                    FollowedQuestTableEnsured = true;
                }
            });
        }

        private static List<FollowedQuestRecord> GetFollowedQuestRecords(Character character)
        {
            if (character == null)
                return new List<FollowedQuestRecord>();

            EnsureFollowedQuestTable();

            return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                .Query<FollowedQuestRecord>(string.Format(FollowedQuestRelator.FetchByOwner, character.Id))
                .ToList());
        }

        private static void SaveFollowedQuest(Character character, ushort questId, short objectiveId)
        {
            if (character == null)
                return;

            EnsureFollowedQuestTable();

            ExecuteDb(() =>
            {
                var database = WorldServer.Instance.DBAccessor.Database;
                var existing = database.Query<FollowedQuestRecord>(
                    "SELECT * FROM characters_followed_quests WHERE OwnerId = @0 AND QuestId = @1 LIMIT 1",
                    character.Id,
                    (int)questId).FirstOrDefault();

                var sortIndex = existing != null
                    ? existing.SortIndex
                    : database.ExecuteScalar<int>(
                        "SELECT COALESCE(MAX(SortIndex), -1) + 1 FROM characters_followed_quests WHERE OwnerId = @0",
                        character.Id);

                database.Execute(
                    "DELETE FROM characters_followed_quests WHERE OwnerId = @0 AND QuestId = @1",
                    character.Id,
                    (int)questId);

                database.Execute(
                    "INSERT INTO characters_followed_quests (OwnerId, QuestId, ObjectiveId, SortIndex, IsNew) VALUES (@0, @1, @2, @3, @4)",
                    character.Id,
                    (int)questId,
                    (int)objectiveId,
                    sortIndex,
                    0);
            });
        }

        private static void RemoveFollowedQuest(Character character, ushort questId)
        {
            if (character == null)
                return;

            EnsureFollowedQuestTable();

            ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                    "DELETE FROM characters_followed_quests WHERE OwnerId = @0 AND QuestId = @1",
                    character.Id,
                    (int)questId));
        }

        private static void RemoveFollowedQuestRecord(Character character, FollowedQuestRecord record)
        {
            if (character == null || record == null)
                return;

            ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                    "DELETE FROM characters_followed_quests WHERE OwnerId = @0 AND QuestId = @1",
                    character.Id,
                    record.QuestId));
        }

        private static void RefreshFollowedQuestOrder(Character character, IEnumerable<ushort> questIds)
        {
            if (character == null || questIds == null)
                return;

            EnsureFollowedQuestTable();

            var orderedQuestIds = questIds.Distinct().ToArray();

            ExecuteDb(() =>
            {
                var database = WorldServer.Instance.DBAccessor.Database;
                var sortIndex = 0;

                foreach (var questId in orderedQuestIds)
                {
                    database.Execute(
                        "UPDATE characters_followed_quests SET SortIndex = @0 WHERE OwnerId = @1 AND QuestId = @2",
                        sortIndex++,
                        character.Id,
                        (int)questId);
                }
            });
        }

        private static QuestActiveDetailedInformations BuildFollowedQuestInformations(Game.Quests.Quest quest, int objectiveId)
        {
            if (quest == null || quest.CurrentStep == null)
                return null;

            var info = quest.GetQuestActiveInformations() as QuestActiveDetailedInformations;
            if (info == null || info.Objectives == null)
                return null;

            if (objectiveId == FollowAllQuestObjectives)
                return info;

            var selectedObjectiveId = (ushort)objectiveId;
            var selectedObjectives = info.Objectives
                .Where(objective => objective != null && objective.ObjectiveId == selectedObjectiveId && objective.ObjectiveStatus)
                .ToArray();

            return selectedObjectives.Length > 0
                ? new QuestActiveDetailedInformations(info.QuestId, info.StepId, selectedObjectives)
                : info;
        }

        private static QuestActiveDetailedInformations BuildFollowedBountyInformations(WorldClient client, BountySlotRecord bounty, int objectiveId)
        {
            if (client == null || bounty == null)
                return null;

            var info = BountyQuestBridge.BuildQuestActiveInformations(client, bounty);
            if (info == null || info.Objectives == null)
                return null;

            if (objectiveId == FollowAllQuestObjectives)
                return info;

            var selectedObjectiveId = (ushort)objectiveId;
            var selectedObjectives = info.Objectives
                .Where(objective => objective != null && objective.ObjectiveId == selectedObjectiveId && objective.ObjectiveStatus)
                .ToArray();

            return selectedObjectives.Length > 0
                ? new QuestActiveDetailedInformations(info.QuestId, info.StepId, selectedObjectives)
                : info;
        }

        public static void SendFollowedQuestsMessage(WorldClient client, bool clearWhenEmpty = false, bool primeCaches = true)
        {
            if (client?.Character == null || !client.Connected)
                return;

            List<FollowedQuestRecord> records;

            try
            {
                records = GetFollowedQuestRecords(client.Character);
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "FollowedQuests: unable to load followed quests for character {0}", client.Character.Id);
                return;
            }

            if (records.Count == 0)
            {
                if (clearWhenEmpty)
                {
                    client.Send(new FollowedQuestsMessage(new QuestActiveDetailedInformations[0]));
                    logger.Info("FollowedQuests: cleared pinned tracker for {0}", client.Character.Name);
                }

                return;
            }

            // Prime client-side quest/overlay caches only for login/manual pinning.
            // Progress refreshes must stay lightweight or rapid bounty updates can block the Area loop.
            if (primeCaches && client.Connected)
                HandleQuestListRequestMessage(client, new QuestListRequestMessage());

            var activeBounties = BountySlotManager.Instance.GetActiveContracts(client.Character);
            var followed = new List<QuestActiveDetailedInformations>();

            foreach (var record in records)
            {
                var quest = client.Character.Quests.FirstOrDefault(q => q.Id == record.QuestId && !q.Finished);
                if (quest != null)
                {
                    var questInfo = BuildFollowedQuestInformations(quest, record.ObjectiveId);
                    if (questInfo != null && questInfo.Objectives.Any(objective => objective.ObjectiveStatus))
                    {
                        followed.Add(questInfo);
                        continue;
                    }
                }

                var bounty = activeBounties.FirstOrDefault(slot => BountyQuestBridge.GetQuestIdForSlot(client, slot) == record.QuestId);
                if (bounty != null)
                {
                    if (record.ObjectiveId != FollowAllQuestObjectives)
                    {
                        SaveFollowedQuest(client.Character, (ushort)record.QuestId, (short)FollowAllQuestObjectives);
                        record.ObjectiveId = FollowAllQuestObjectives;
                        logger.Debug("FollowedQuests: normalized bounty quest {0} to follow all objectives for {1}",
                            record.QuestId, client.Character.Name);
                    }

                    if (primeCaches && client.Connected)
                        BountyQuestBridge.SendBountyQuestOverlays(client, bounty, false);

                    var bountyInfo = BuildFollowedBountyInformations(client, bounty, record.ObjectiveId);
                    if (bountyInfo != null && bountyInfo.Objectives.Any(objective => objective.ObjectiveStatus))
                    {
                        followed.Add(bountyInfo);
                        continue;
                    }
                }

                RemoveFollowedQuestRecord(client.Character, record);
            }

            if (followed.Count > 0)
            {
                if (!client.Connected)
                    return;

                client.Send(new FollowedQuestsMessage(followed.ToArray()));
                logger.Info("FollowedQuests: restored {0} pinned quests for {1}", followed.Count, client.Character.Name);
            }
            else
            {
                if (!client.Connected)
                    return;

                client.Send(new FollowedQuestsMessage(new QuestActiveDetailedInformations[0]));
                logger.Info("FollowedQuests: cleared pinned tracker for {0}", client.Character.Name);
            }
        }

        /// <summary>
        /// Converts a bounty slot to a QuestActiveDetailedInformations for inclusion in QuestListMessage.
        /// Multi-target aware: builds one objective per target.
        /// </summary>
        private static QuestActiveDetailedInformations GetBountyQuestInformations(WorldClient client, BountySlotRecord slot)
        {
            return BountyQuestBridge.BuildQuestActiveInformations(client, slot);
        }

        /// <summary>
        /// Sends overlay data for active bounty contracts so they appear correctly in the grimoire.
        /// CRITICAL: Overlays must be sent in correct order:
        /// 1. QuestObjectiveTypes and QuestObjectives FIRST
        /// 2. I18n
        /// 3. QuestSteps LAST (triggers UI reload)
        /// </summary>
        private static void SendBountyOverlays(WorldClient client, List<BountySlotRecord> bounties)
        {
            if (bounties == null || bounties.Count == 0)
                return;

            BountyQuestBridge.SendBountyQuestCategoryOverlays(client, bounties);

            foreach (var slot in bounties)
            {
                BountyQuestBridge.SendBountyQuestOverlays(client, slot, false);
            }

            logger.Info("[BountyQuestList] Sent overlays for {0} active bounty contracts", bounties.Count);
        }

        /// <summary>
        /// Handles QuestStepInfoRequest for bounty pseudo-quests (IDs 31000-31999).
        /// Sends overlay data and QuestStepInfoMessage with bounty details.
        /// Multi-target aware: sends one objective per target.
        /// CRITICAL: Overlays must be sent in correct order to avoid race conditions:
        /// 1. QuestObjectiveTypes and QuestObjectives FIRST (cached before UI reload)
        /// 2. I18n
        /// 3. QuestSteps LAST (triggers UI reload)
        /// </summary>
        private static void HandleBountyQuestStepInfoRequest(WorldClient client, ushort questId)
        {
            // Find the bounty slot that corresponds to this quest ID
            var activeBounties = BountySlotManager.Instance.GetActiveContracts(client.Character);
            var bounty = activeBounties.FirstOrDefault(b => BountyQuestBridge.GetQuestIdForSlot(client, b) == questId);

            if (bounty == null)
            {
                logger.Warn("[BountyQuestStepInfo] No active bounty found for questId={0}", questId);
                client.Send(new QuestStepInfoMessage(new QuestActiveInformations(questId)));
                return;
            }

            var stepId = (ushort)BountyQuestBridge.GetStepIdForSlot(client, bounty);
            var targets = bounty.Targets;

            // Build objective IDs for all targets
            var objectiveIds = new List<ushort>();
            for (int i = 0; i < targets.Count; i++)
            {
                objectiveIds.Add((ushort)BountyQuestBridge.GetObjectiveIdForTarget(client, bounty, i));
            }

            BountyQuestBridge.SendBountyQuestOverlays(client, bounty, false);

            // ============================================================
            // STEP 7: Send QuestStepInfoMessage with ALL objectives
            // ============================================================
            var objectives = new List<QuestObjectiveInformations>();
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                var objectiveId = objectiveIds[i];
                var liveParams = BountyQuestBridge.BuildLiveDialogParams(bounty, target);

                logger.Debug("[BountyQuestStepInfo] Live dialogParams for objective {0} (slot {1}, monster {2}): [{3}]",
                    objectiveId, bounty.Id, target.MonsterId, string.Join("|", liveParams));

                // Reuse the overlay's dialog-param shape so the grimoire resolves the
                // monster/item name placeholder. Sending [currentCount, targetCount]
                // here breaks the {chatmonster,...} substitution and renders "null".
                objectives.Add(new QuestObjectiveInformationsWithCompletion(
                    objectiveId,
                    !target.IsComplete,
                    liveParams,
                    (ushort)target.CurrentCount,
                    (ushort)target.TargetCount
                ));
            }

            client.Send(new QuestStepInfoMessage(
                new QuestActiveDetailedInformations(questId, stepId, objectives.ToArray())
            ));

            logger.Info("[BountyQuestStepInfo] Sent step info for bounty questId={0} slotId={1}: {2} targets",
                questId, bounty.Id, targets.Count);
        }

        [WorldHandler(QuestListRequestMessage.Id)]
        public static void HandleQuestListRequestMessage(WorldClient client, QuestListRequestMessage message)
        {
            var finished = client.Character.Quests.Where(x => x.Finished).Select(x => x.Id).ToArray();

            var activeCandidates = client.Character.Quests.Where(x => !x.Finished).ToList();
            var active = activeCandidates
                .Where(x => x.Template != null && x.CurrentStep != null && x.CurrentStep.Objectives != null && x.CurrentStep.Objectives.Count > 0)
                .ToArray();

            var skipped = activeCandidates.Where(x => x.Template == null || x.CurrentStep == null || x.CurrentStep.Objectives == null || x.CurrentStep.Objectives.Count == 0).ToList();

            foreach (var quest in active)
            {
                // Active quest - no verbose logging
            }

            foreach (var quest in skipped)
            {
                // Log on server; do not notify player via chat for missing templates
                logger.Warn("Quest {0} ignored (missing template or step).", quest.Id);
            }

            // Filter quests that need overlay updates (fingerprint changed)
            var questsNeedingOverlay = active.Where(q => q.Id < 30000 && ShouldSendQuestOverlay(client, q)).ToArray();

            // Send overlays and i18n ONLY for quests that changed
            var collectedTextIds = new HashSet<uint>();

            if (questsNeedingOverlay.Length > 0)
            {
                var activeTemplates = questsNeedingOverlay.Where(x => x.Template != null).Select(x => x.Template).ToArray();
                if (activeTemplates.Length > 0)
                {
                    // Quest overlay (module "Quests")
                    Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestOverlay(client, activeTemplates);
                    foreach (var nameId in activeTemplates.Select(t => t.NameId).Where(id => id > 0))
                    {
                        collectedTextIds.Add((uint)nameId);
                    }
                }

                // Current steps for quests that changed (deduplicated)
                var currentSteps = questsNeedingOverlay
                    .Select(x => x.CurrentStep != null ? x.CurrentStep.Template : null)
                    .Where(step => step != null)
                    .GroupBy(step => step.Id)
                    .Select(group => group.First())
                    .ToArray();

                if (currentSteps.Length > 0)
                {
                    Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestStepsOverlay(client, currentSteps);

                    foreach (var stepTemplate in currentSteps)
                    {
                        if (stepTemplate.NameId > 0)
                            collectedTextIds.Add(stepTemplate.NameId);
                        if (stepTemplate.DescriptionId > 0)
                            collectedTextIds.Add(stepTemplate.DescriptionId);

                        if (stepTemplate.Rewards != null && stepTemplate.Rewards.Length > 0)
                        {
                            Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestStepRewardsOverlay(client, stepTemplate, stepTemplate.Rewards);
                        }
                    }
                }

                // Objectives & objective types overlays
                var questObjectives = questsNeedingOverlay
                    .SelectMany(x => x.CurrentStep != null && x.CurrentStep.Objectives != null ? x.CurrentStep.Objectives : Enumerable.Empty<Game.Quests.QuestObjective>())
                    .Where(obj => obj != null)
                    .ToArray();

                if (questObjectives.Length > 0)
                {
                    Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestObjectivesOverlay(client, questObjectives);

                    var typeIds = questObjectives
                        .Select(o => o.Template != null ? o.Template.TypeId : 0)
                        .Where(id => id > 0)
                        .Distinct()
                        .ToArray();

                    if (typeIds.Length > 0)
                    {
                        Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestObjectiveTypesOverlay(client, typeIds);

                        foreach (var typeId in typeIds)
                        {
                            try
                            {
                                var nameId = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                                    .Query<int>("SELECT NameId FROM quests_objectives_types WHERE Id = @id", new { id = typeId })
                                    .FirstOrDefault());
                                if (nameId > 0)
                                    collectedTextIds.Add((uint)nameId);
                            }
                            catch
                            {
                                // ignore DB lookup failures; fallback texts handled later
                            }
                        }
                    }
                }

                if (collectedTextIds.Count > 0)
                {
                    Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendI18nPairs(client, collectedTextIds);
                }

                logger.Info("QuestOverlay: Sent overlays for {0} quests (changed), skipped {1} quests (cached)",
                    questsNeedingOverlay.Length, active.Length - questsNeedingOverlay.Length);
            }
            else
            {
                // All quests cached, no overlay updates needed
            }

            // Finished bounty ids stay out of the finished list: they are not in
            // Quests.d2o and 2.73 QuestFrame walks completed quests without overlay.
            var finished273 = finished.Where(id => id < 30000).ToArray();
            var finishedCounts273 = new ushort[finished273.Length];
            var skippedBountyFinished = finished.Length - finished273.Length;

            var activeSlim = active
                .Where(x => x.Id < 30000)
                .Select(x =>
                {
                    var objectives = x.CurrentStep != null && x.CurrentStep.Objectives != null
                        ? x.CurrentStep.Objectives.Select(o => o.GetQuestObjectiveInformations()).ToArray()
                        : new QuestObjectiveInformations[0];
                    return new QuestActiveDetailedInformations((ushort)x.Id, (ushort)x.CurrentStep.Id, objectives);
                }).ToList();

            var activeBounties = BountySlotManager.Instance.GetActiveContracts(client.Character) ??
                                 new List<BountySlotRecord>();
            // Overlay first, then ids: 2.73 Quest.getQuestById uses GameData.getObject
            // which reads the Solofus overlay. FollowedQuests is sent after IsInWorld
            // so QuestList.addQuest sees the overlay (and null-checks followable).
            SendBountyOverlays(client, activeBounties);
            foreach (var bounty in activeBounties)
            {
                if (bounty == null)
                    continue;
                var bountyInfo = GetBountyQuestInformations(client, bounty);
                if (bountyInfo != null)
                    activeSlim.Add(bountyInfo);
            }
            logger.Info(
                "QuestList: overlays+ids for {0} (finished bounty skipped={1}, active bounty slots={2}, total active={3})",
                client.Character.Name,
                skippedBountyFinished,
                activeBounties.Count,
                activeSlim.Count);

            client.Send(new QuestListMessage(finished273, finishedCounts273, activeSlim.ToArray(), new ushort[0]));
            logger.Info("[LOGIN-273] QuestList finished={0} active={1} for {2}",
                finished273.Length,
                activeSlim.Count,
                client.Character.Name);
        }

        public static void SendQuestListMessage(IPacketReceiver client)
        {
            client.Send(new QuestListMessage(new ushort[0], new ushort[0], new QuestActiveInformations[0], new ushort[0]));
        }

        [WorldHandler(QuestObjectiveValidationMessage.Id)]
        public static void HandleQuestObjectiveValidationMessage(WorldClient client, QuestObjectiveValidationMessage message)
        {
            var quest = client.Character.Quests.FirstOrDefault(x => x.Id == message.QuestId && !x.Finished);

            if (quest == null)
                return;

            var objective = quest.CurrentStep.Objectives.FirstOrDefault(x => !x.Finished && (ushort)x.ObjectiveRecord.ObjectiveId == message.ObjectiveId);

            if (objective != null && objective.Template.Type == QuestObjectiveTypeEnum.NONE)
                objective.CompleteObjective();

            //Fixe tuto
            if (quest.Id == 489 && objective.Template.Id == 3510)
                quest.CurrentStep.Objectives.FirstOrDefault(x => !x.Finished && x.ObjectiveRecord.ObjectiveId == 3511).CompleteObjective();

            RefreshQuestNpcOverlays(client, quest.Id);
        }

        [WorldHandler(QuestStepInfoRequestMessage.Id)]
        public static void HandleQuestStepInfoRequestMessage(WorldClient client, QuestStepInfoRequestMessage message)
        {
            // SOLOFUS: Check if this is a bounty pseudo-quest (IDs 31000-31999)
            if (message.QuestId >= BountyQuestBridge.BOUNTY_QUEST_BASE_ID && 
                message.QuestId < BountyQuestBridge.BOUNTY_QUEST_BASE_ID + 1000)
            {
                HandleBountyQuestStepInfoRequest(client, message.QuestId);
                return;
            }

            var quest = client.Character.Quests.FirstOrDefault(x => x.Id == message.QuestId);

            if (quest == null)
                return;

            if (quest.Finished)
            {
                client.Send(new QuestStepInfoMessage(new QuestActiveInformations(quest.Id)));
            }
            else
            {
                // Check if overlay needs to be sent based on fingerprint
                var shouldSendOverlay = ShouldSendQuestOverlay(client, quest);

                // Overlay + I18n for the current step (only if changed)
                var stepTemplate = quest.CurrentStep != null ? quest.CurrentStep.Template : null;
                if (stepTemplate != null && shouldSendOverlay)
                {
                    if (quest.Template != null)
                    {
                        // Cache quest template on client so quest name/metadata are always available
                        Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestOverlay(client, new QuestTemplate[] { quest.Template });
                    }

                    // CRITICAL: Send overlays in correct order to avoid race conditions
                    // 1. Send ObjectiveTypes and Objectives FIRST (so they're cached before QuestStep triggers UI)
                    // 2. Send I18n
                    // 3. Send QuestSteps LAST (this triggers UI to reload, and by then all data is ready)

                    if (stepTemplate.Objectives != null && stepTemplate.Objectives.Length > 0)
                    {
                        // 1a. Send QuestObjectiveTypes overlay
                        var typeIds = stepTemplate.Objectives.Select(o => o.TypeId).Distinct().ToArray();
                        if (typeIds.Length > 0)
                        {
                            Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestObjectiveTypesOverlay(client, typeIds);
                        }

                        // 1b. Send QuestObjectives overlay
                        var questObjectives = quest.CurrentStep != null
                            ? quest.CurrentStep.Objectives
                            : null;

                        if (questObjectives != null)
                        {
                            Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestObjectivesOverlay(client, questObjectives);
                        }
                    }

                    // Send QuestStepRewards overlay if rewards exist
                    if (stepTemplate.Rewards != null && stepTemplate.Rewards.Length > 0)
                    {
                        var logger = LogManager.GetCurrentClassLogger();
                        if (logger.IsDebugEnabled)
                        {
                            logger.Debug($"Processing Step {stepTemplate.Id} rewards. Count: {stepTemplate.Rewards.Length}");
                            foreach (var reward in stepTemplate.Rewards)
                            {
                                logger.Debug($"Reward {reward.Id} - ItemsCSV: '{reward.ItemsRewardCSV}', QtysCSV: '{reward.ItemQuantitiesRewardCSV}'");
                            }
                        }
                        Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestStepRewardsOverlay(client, stepTemplate, stepTemplate.Rewards);
                    }

                    // 2. Send I18n pairs
                    var textIds = new List<uint>();
                    if (quest.Template != null && quest.Template.NameId > 0) textIds.Add((uint)quest.Template.NameId);
                    if (stepTemplate.NameId != 0) textIds.Add(stepTemplate.NameId);
                    if (stepTemplate.DescriptionId != 0) textIds.Add(stepTemplate.DescriptionId);

                    // Legacy DialogId no longer used (overlay system active)
                    // Quest step I18n is now managed via overlay system

                    // Add QuestObjectiveType nameIds for text templates
                    if (stepTemplate.Objectives != null && stepTemplate.Objectives.Length > 0)
                    {
                        foreach (var typeId in stepTemplate.Objectives.Select(o => o.TypeId).Distinct())
                        {
                            try
                            {
                                var nameId = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                                    .Query<int>("SELECT NameId FROM quests_objectives_types WHERE Id = @id", new { id = typeId })
                                    .FirstOrDefault());
                                if (nameId > 0)
                                {
                                    textIds.Add((uint)nameId);
                                }
                                else
                                {
                                    uint fallbackNameId;
                                    if (ClientOverlayService.Instance.TryGetObjectiveTypeFallback(typeId, out fallbackNameId) && fallbackNameId != 0)
                                    {
                                        textIds.Add(fallbackNameId);
                                    }
                                }
                            }
                            catch { /* ignore */ }
                        }
                    }

                    if (textIds.Count > 0)
                        Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendI18nPairs(client, textIds.Distinct());

                    // 3. Send QuestSteps overlay LAST (this triggers UI, so all data must be ready)
                    Stump.Server.WorldServer.Services.ClientOverlayService.Instance.SendQuestStepsOverlay(client, new QuestStepTemplate[] { stepTemplate });

                }
                else if (!shouldSendOverlay)
                {
                    // Skipped overlays - fingerprint unchanged
                }


                // Quest overlay system handles objective display
                client.Send(new QuestStepInfoMessage(quest.GetQuestActiveInformations()));
            }
        }

        public static void SendRefreshMapQuestWithout(WorldClient client, int questId)
        {
            client.Send(new ListMapNpcsQuestStatusUpdateMessage(new[]
            {
                new MapNpcQuestInfo(
                    client.Character.Map.Id,
                    new int[0],
                    new[] { new GameRolePlayNpcQuestFlag(new ushort[] { (ushort)questId }, new ushort[0]) })
            }));
        }

        private static void RefreshQuestNpcOverlays(WorldClient client, int questId)
        {
            if (client == null)
                return;

            var character = client.Character;
            if (character == null)
                return;

            var map = character.Map;
            if (map == null)
                return;

            foreach (var npc in map.GetActors<Npc>())
            {
                var profile = NpcProfileCache.Instance.Get(npc.Template.Id);
                if (profile == null)
                    continue;

                var hasQuestScene = profile.Scenes.Any(scene =>
                    scene != null && scene.IsQuestScene && scene.QuestId.HasValue && scene.QuestId.Value == questId);

                if (!hasQuestScene)
                    continue;

                var overlayPacket = NpcOverlayService.Composer.Compose(character, npc);
                if (overlayPacket != null)
                {
                    ClientOverlayService.Instance.SendNpcDialogOverlay(client, overlayPacket);
                }
            }
        }

        public static void SendQuestStepValidatedMessage(WorldClient client, ushort questId, ushort stepId)
        {
            client.Send(new QuestStepValidatedMessage(questId, stepId));
        }

        public static void SendQuestStepStartedMessage(WorldClient client, ushort questId, ushort stepId)
        {
            client.Send(new QuestStepStartedMessage(questId, stepId));
        }

        public static void SendQuestObjectiveValidatedMessage(WorldClient client, ushort questId, ushort objectiveId)
        {
            client.Send(new QuestObjectiveValidatedMessage(questId, objectiveId));
        }

        [WorldHandler(BountyAbandonRequestMessage.Id)]
        public static void HandleBountyAbandonRequestMessage(WorldClient client, BountyAbandonRequestMessage message)
        {
            if (client?.Character == null || message == null)
                return;

            BountyQuestBridge.TryAbandonSelectedQuest(client, message.QuestId);
        }

        [WorldHandler(FollowQuestObjectiveRequestMessage.Id)]
        public static void HandleFollowQuestObjectiveRequestMessage(WorldClient client, FollowQuestObjectiveRequestMessage message)
        {
            if (client?.Character == null)
                return;

            var quest = client.Character.Quests.FirstOrDefault(q => q.Id == message.QuestId && !q.Finished);
            if (quest == null || quest.CurrentStep == null)
            {
                var bounty = BountySlotManager.Instance.GetActiveContracts(client.Character)
                    .FirstOrDefault(slot => BountyQuestBridge.GetQuestIdForSlot(client, slot) == message.QuestId);

                if (bounty != null)
                {
                    SaveFollowedQuest(client.Character, message.QuestId, (short)FollowAllQuestObjectives);
                    SendFollowedQuestsMessage(client);
                }

                return;
            }

            // Convert signed short to unsigned for proper comparison
            // ObjectiveId can be negative if the original ID exceeds short.MaxValue
            var clientObjectiveId = (ushort)message.ObjectiveId;

            // Find the objective by ID (mask to ushort since client uses VarUShort)
            var objective = message.ObjectiveId == FollowAllQuestObjectives
                ? quest.CurrentStep.Objectives.FirstOrDefault(o => o != null && !o.Finished && o.Template != null)
                : quest.CurrentStep.Objectives.FirstOrDefault(o =>
                    ((ushort)(o.ObjectiveRecord?.ObjectiveId & 0xFFFF)) == clientObjectiveId ||
                    ((ushort)(o.Template?.Id & 0xFFFF)) == clientObjectiveId);

            if (objective == null || objective.Template == null)
                return;

            SaveFollowedQuest(client.Character, message.QuestId, message.ObjectiveId);
            SendFollowedQuestsMessage(client);

            var coordsX = objective.Template.CoordsX;
            var coordsY = objective.Template.CoordsY;

            // Fallback for objectives where only MapId is defined (or coords were not populated)
            if (coordsX == 0 && coordsY == 0 && objective.Template.MapId > 0)
            {
                try
                {
                    var pos = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                        .Query<MapPositionRecord>("SELECT * FROM world_maps_positions WHERE Id = @id LIMIT 1", new { id = objective.Template.MapId })
                        .FirstOrDefault());

                    if (pos != null)
                    {
                        coordsX = pos.PosX;
                        coordsY = pos.PosY;
                    }
                }
                catch
                {
                    // ignore DB lookup failures; keep coords as-is
                }
            }

            // Skip if no valid coordinates (area objectives don't have specific coords)
            if (coordsX == 0 && coordsY == 0)
                return;

            // Send CompassUpdateMessage with quest type
            var coords = new MapCoordinates((short)coordsX, (short)coordsY);
            client.Send(new CompassUpdateMessage((sbyte)CompassTypeEnum.COMPASS_TYPE_QUEST, coords));
        }

        [WorldHandler(UnfollowQuestObjectiveRequestMessage.Id)]
        public static void HandleUnfollowQuestObjectiveRequestMessage(WorldClient client, UnfollowQuestObjectiveRequestMessage message)
        {
            if (client?.Character == null)
                return;

            // The client sends this request when one completed objective is
            // removed from the tracker. Only objectiveId=-1 means that the
            // player wants to stop following the whole quest.
            if (message.ObjectiveId != FollowAllQuestObjectives)
            {
                logger.Debug("UnfollowQuestObjective: kept quest {0} followed after removing objective {1}",
                    message.QuestId, message.ObjectiveId);
                return;
            }

            var activeBounty = BountySlotManager.Instance.GetActiveContracts(client.Character)
                .FirstOrDefault(slot => BountyQuestBridge.GetQuestIdForSlot(client, slot) == message.QuestId);

            if (activeBounty != null)
            {
                RemoveFollowedQuest(client.Character, message.QuestId);
                SendFollowedQuestsMessage(client, true, primeCaches: false);
                client.Send(new CompassResetMessage((sbyte)CompassTypeEnum.COMPASS_TYPE_QUEST));
                logger.Info("BountyQuestUnfollow: Character {0} stopped following bounty quest {1} slot {2}",
                    client.Character.Name, message.QuestId, activeBounty.Id);
                return;
            }

            RemoveFollowedQuest(client.Character, message.QuestId);
            SendFollowedQuestsMessage(client, true, primeCaches: false);

            // Send CompassResetMessage to remove the quest compass
            client.Send(new CompassResetMessage((sbyte)CompassTypeEnum.COMPASS_TYPE_QUEST));

            logger.Debug("UnfollowQuestObjective: Reset compass for quest {0} objective {1}", message.QuestId, message.ObjectiveId);
        }

        [WorldHandler(RefreshFollowedQuestsOrderRequestMessage.Id)]
        public static void HandleRefreshFollowedQuestsOrderRequestMessage(WorldClient client, RefreshFollowedQuestsOrderRequestMessage message)
        {
            if (client?.Character == null || message?.Quests == null)
                return;

            RefreshFollowedQuestOrder(client.Character, message.Quests);
        }
    }
}

namespace Stump.Server.WorldServer.Handlers.Context.RolePlay
{
    internal static class WorldServerDbExecutor
    {
        public static T Execute<T>(SelfRunningTaskPool ioPool, Func<T> func)
        {
            if (func == null)
                throw new ArgumentNullException(nameof(func));

            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            T result = default(T);
            ExceptionDispatchInfo captured = null;

            using (var done = new ManualResetEventSlim(false))
            {
                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        captured = ExceptionDispatchInfo.Capture(ex);
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                done.Wait();
            }

            captured?.Throw();
            return result;
        }

        public static void Execute(SelfRunningTaskPool ioPool, Action action)
        {
            Execute(ioPool, () =>
            {
                action();
                return true;
            });
        }
    }
}

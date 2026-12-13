using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.I18N;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Bridge to display bounty contracts as secondary quests in the grimoire.
    /// Uses overlay system to inject virtual Quest/QuestStep/QuestObjective data.
    /// ID Range: 31000-31999 (reserved for bounty pseudo-quests)
    /// Supports multi-target bounties with multiple objectives displayed.
    /// </summary>
    public static class BountyQuestBridge
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        // ID ranges for bounty pseudo-quests
        // Each bounty slot gets a session-local key to avoid stale client overlay collisions.
        public const int BOUNTY_QUEST_BASE_ID = 31000;
        private const int BOUNTY_QUEST_ID_COUNT = 1000;
        public const int BOUNTY_QUEST_CATEGORY_ID = 9; // Secondary quests category
        private const uint BOUNTY_I18N_BASE_ID = 990000;
        private const int BOUNTY_QUEST_CATEGORY_BASE_ID = 28000;
        private const int BOUNTY_QUEST_CATEGORY_ORDER_BASE = 1000;
        private const uint BOUNTY_CATEGORY_I18N_BASE_ID = 991000;

        // Base ID for bounty objectives (different from quest IDs).
        // Keep generated ids under 32768: this client reads VarUhShort through readVarShort(),
        // so values over short.MaxValue sign-flip and no longer match overlay objects.
        private const int BOUNTY_OBJECTIVE_BASE_ID = 32000;
        private const int MAX_TARGETS_PER_BOUNTY = 4; // Reserve 4 slots per bounty for objectives
        private const int BOUNTY_OBJECTIVE_GROUP_COUNT = (short.MaxValue - BOUNTY_OBJECTIVE_BASE_ID + 1) / MAX_TARGETS_PER_BOUNTY;
        private const int BOUNTY_REWARD_BASE_ID = 32000;
        internal const short QUEST_STARTED_INFO_MESSAGE_ID = 54; // "Nouvelle quête : <b>$quest%1</b>"

        /// <summary>
        /// Called when a bounty contract is accepted.
        /// Sends overlay data to make the bounty appear as a quest with multiple objectives.
        /// CRITICAL: Overlays must be sent in correct order:
        /// 1. QuestObjectiveTypes and QuestObjectives FIRST
        /// 2. I18n
        /// 3. QuestSteps LAST (triggers UI reload)
        /// </summary>
        public static void OnBountyAccepted(Character character, BountySlotRecord slot)
        {
            if (character?.Client == null || slot == null)
                return;

            var client = character.Client;
            var questId = GetQuestIdForSlot(client, slot);
            var stepId = GetStepIdForSlot(client, slot);
            var targets = slot.Targets;
            var objectiveIds = new List<int>();
            for (int i = 0; i < targets.Count; i++)
            {
                objectiveIds.Add(GetObjectiveIdForTarget(client, slot, i));
            }

            Logger.Info("[BountyQuestBridge] Sending bounty as quest: SlotId={0} -> QuestId={1}, StepId={2}, Objectives={3}",
                slot.Id, questId, stepId, string.Join(",", objectiveIds));

            SendBountyQuestOverlays(client, slot);

            // STEP 7: Send QuestStartedMessage to trigger UI
            client.Send(new QuestStartedMessage((ushort)questId));
            character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, QUEST_STARTED_INFO_MESSAGE_ID, questId);

            // STEP 8: Send QuestStepStartedMessage 
            client.Send(new QuestStepStartedMessage((ushort)questId, (ushort)stepId));

            // STEP 9: Send detailed quest info so QuestFrame immediately registers the bounty as an active quest.
            client.Send(new QuestStepInfoMessage(BuildQuestActiveInformations(slot)));

            Logger.Info("[BountyQuestBridge] Bounty quest sent successfully for slot {0} with {1} targets", slot.Id, targets.Count);
        }

        internal static void SendBountyQuestOverlays(WorldClient client, BountySlotRecord slot, bool includeCategory = true)
        {
            if (client == null || slot == null)
                return;

            var questId = GetQuestIdForSlot(client, slot);
            var stepId = GetStepIdForSlot(client, slot);
            var targets = slot.Targets;

            var objectiveIds = new List<int>();
            for (int i = 0; i < targets.Count; i++)
            {
                objectiveIds.Add(GetObjectiveIdForTarget(client, slot, i));
            }

            var slotKey = GetSlotKey(client, slot);
            var nameI18nId = GetNameI18nId(slotKey);
            var descI18nId = GetDescriptionI18nId(slotKey);

            // Make the dynamic objective targets resolvable by the client before
            // the quest text is formatted. The rich dialog tags below
            // ({chatmonster,id} / {item,id}) are what produce the real name and
            // the encyclopedia hyperlink in the grimoire.
            SendBountyTargetEntityOverlays(client, slot, targets);

            // STEP 1: Send QuestObjectiveType overlay FIRST
            SendBountyQuestObjectiveTypeOverlay(client);

            // STEP 2: Send QuestObjectives overlay for ALL targets
            SendBountyQuestObjectivesOverlay(client, slot, objectiveIds, stepId);

            // STEP 3: Send I18n
            SendBountyI18n(client, slot, nameI18nId, descI18nId);

            // STEP 3b: Send the dynamic zone category used by the bounty quest.
            if (includeCategory)
                SendBountyQuestCategoryOverlays(client, new[] { slot });

            // STEP 4: Send Quest overlay
            SendBountyQuestOverlay(client, slot, questId, nameI18nId);

            // STEP 5: Send QuestStepRewards overlay for the treasure item
            var rewardId = GetRewardIdForSlot(client, slot);
            SendBountyQuestRewardsOverlay(client, slot, stepId, rewardId);

            // STEP 6: Send QuestStep overlay LAST (triggers UI reload) with ALL objective IDs and reward
            SendBountyQuestStepOverlay(client, slot, stepId, nameI18nId, descI18nId, objectiveIds, rewardId);
        }

        private static void SendBountyTargetEntityOverlays(WorldClient client, BountySlotRecord slot, IEnumerable<BountyTarget> targets)
        {
            if (client == null || slot == null || targets == null)
                return;

            var targetIds = targets
                .Where(target => target != null && target.MonsterId > 0)
                .Select(target => target.MonsterId)
                .Distinct()
                .ToArray();

            if (targetIds.Length == 0)
                return;

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters)
            {
                var monsters = targetIds
                    .Select(id => MonsterManager.Instance.GetTemplate(id))
                    .Where(monster => monster != null)
                    .ToArray();

                ClientOverlayService.Instance.SendMonsterOverlay(client, monsters);
                return;
            }

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.HarvestItems ||
                slot.ObjectiveTypeEnum == BountyObjectiveType.CraftItems)
            {
                var items = targetIds
                    .Select(id => ItemManager.Instance.TryGetTemplate(id))
                    .Where(item => item != null)
                    .ToArray();

                ClientOverlayService.Instance.SendItemsOverlay(client, items);
            }
        }

        /// <summary>
        /// Called when bounty progress is updated.
        /// Updates ALL quest objectives in the grimoire (multi-target aware).
        /// </summary>
        public static void OnBountyProgressUpdated(Character character, BountySlotRecord slot, bool refreshFollowedTracker = true)
        {
            if (character?.Client == null || slot == null)
                return;

            var client = character.Client;
            var targets = slot.Targets;

            // Build objective IDs
            var objectiveIds = new List<int>();
            for (int i = 0; i < targets.Count; i++)
            {
                objectiveIds.Add(GetObjectiveIdForTarget(client, slot, i));
            }

            // Resend ALL objectives overlay with updated progress
            SendBountyQuestObjectivesOverlay(client, slot, objectiveIds, GetStepIdForSlot(client, slot));

            // Send QuestStepInfoMessage with ALL objectives to refresh UI
            client.Send(new QuestStepInfoMessage(BuildQuestActiveInformations(slot)));
            if (refreshFollowedTracker)
                RefreshFollowedQuestTracker(character);
        }

        internal static QuestActiveDetailedInformations BuildQuestActiveInformations(BountySlotRecord slot)
        {
            return BuildQuestActiveInformations(null, slot);
        }

        internal static QuestActiveDetailedInformations BuildQuestActiveInformations(WorldClient client, BountySlotRecord slot)
        {
            var questId = (ushort)GetQuestIdForSlot(client, slot);
            var stepId = (ushort)GetStepIdForSlot(client, slot);
            var targets = slot.Targets;

            // Auto-heal: if ALL targets have monsterId=0, the TargetsJson was
            // corrupted (e.g. migration or save-cycle bug).  Regenerate from the
            // zone monster pool so the grimoire shows real names immediately instead
            // of "Monstre #0".  This covers already-active slots that won't pass
            // through AcceptContract again.
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters &&
                targets.Count > 0 &&
                targets.All(t => t.MonsterId <= 0) &&
                client?.Character != null)
            {
                Logger.Warn("[BountyQuestBridge] Slot {0} has {1} corrupted target(s), attempting heal via slot manager",
                    slot.Id, targets.Count);
                try
                {
                    BountySlotManager.Instance.HealCorruptedSlotTargets(client.Character, slot);
                    targets = slot.Targets; // refresh after heal
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BountyQuestBridge] Failed to heal slot {0} targets", slot.Id);
                }
            }

            var objectives = new List<QuestObjectiveInformations>();

            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                var objectiveId = GetObjectiveIdForTarget(client, slot, i);
                var liveParams = BuildLiveDialogParams(slot, target);

                // dialogParams MUST match the placeholders in the QuestObjective overlay's
                // displayText (built by GetObjectiveDisplayText). Sending [currentCount, targetCount]
                // here breaks the grimoire render — the client substitutes the monster name slot
                // with a count, then the chatmonster lookup fails and the objective shows "null".
                Logger.Debug("[BountyQuestBridge] Live questInfo dialogParams for objective {0} (slot {1}, monster {2}): [{3}]",
                    objectiveId, slot.Id, target.MonsterId, string.Join("|", liveParams));

                if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
                {
                    objectives.Add(new QuestObjectiveInformations(
                        (ushort)objectiveId,
                        !target.IsComplete,
                        liveParams
                    ));
                    continue;
                }

                objectives.Add(new QuestObjectiveInformationsWithCompletion(
                    (ushort)objectiveId,
                    !target.IsComplete,
                    liveParams,
                    (ushort)target.CurrentCount,
                    (ushort)target.TargetCount
                ));
            }

            return new QuestActiveDetailedInformations(questId, stepId, objectives.ToArray());
        }

        /// <summary>
        /// Called when bounty is completed.
        /// Sends quest completion messages for ALL objectives.
        /// </summary>
        public static void OnBountyCompleted(Character character, BountySlotRecord slot)
        {
            if (character?.Client == null || slot == null)
                return;

            var client = character.Client;
            var questId = GetQuestIdForSlot(client, slot);
            var stepId = GetStepIdForSlot(client, slot);
            var targets = slot.Targets;

            // Send objective validated for ALL objectives
            for (int i = 0; i < targets.Count; i++)
            {
                var objectiveId = GetObjectiveIdForTarget(client, slot, i);
                client.Send(new QuestObjectiveValidatedMessage((ushort)questId, (ushort)objectiveId));
            }

            // Send step validated
            client.Send(new QuestStepValidatedMessage((ushort)questId, (ushort)stepId));

            // Send quest validated (finished)
            client.Send(new QuestValidatedMessage((ushort)questId));
            character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 56, questId);
            RefreshFollowedQuestTracker(character);
            ReleaseSessionIds(client, slot);

            Logger.Info("[BountyQuestBridge] Bounty quest completed: SlotId={0}, QuestId={1}, Targets={2}", 
                slot.Id, questId, targets.Count);
        }

        internal static void ReleaseSessionIds(WorldClient client, BountySlotRecord slot)
        {
            if (client == null || slot == null)
                return;

            int questId;
            if (client.BountySlotQuestIds.TryGetValue(slot.Id, out questId))
            {
                client.BountySlotQuestIds.Remove(slot.Id);
                client.BountyQuestSlotIds.Remove(questId);
                client.RetiredBountyQuestIds.Add(questId);
                client.InvalidateQuestOverlayCache(questId);
            }

            int objectiveGroupKey;
            if (client.BountySlotObjectiveGroupIds.TryGetValue(slot.Id, out objectiveGroupKey))
            {
                client.BountySlotObjectiveGroupIds.Remove(slot.Id);
                client.BountyObjectiveGroupSlotIds.Remove(objectiveGroupKey);
                client.RetiredBountyObjectiveGroupIds.Add(objectiveGroupKey);
            }
        }

        /// <summary>
        /// Called when a single bounty objective is completed.
        /// Sends QuestObjectiveValidatedMessage for that objective only.
        /// </summary>
        public static void OnBountyObjectiveCompleted(Character character, BountySlotRecord slot, int targetIndex, bool refreshFollowedTracker = true)
        {
            if (character?.Client == null || slot == null)
                return;

            if (targetIndex < 0 || targetIndex >= slot.Targets.Count)
                return;

            var questId = GetQuestIdForSlot(character.Client, slot);
            var objectiveId = GetObjectiveIdForTarget(character.Client, slot, targetIndex);

            character.Client.Send(new QuestObjectiveValidatedMessage((ushort)questId, (ushort)objectiveId));
            if (refreshFollowedTracker)
                RefreshFollowedQuestTracker(character);
            Logger.Debug("[BountyQuestBridge] Objective validated: SlotId={0}, QuestId={1}, ObjectiveId={2}",
                slot.Id, questId, objectiveId);
        }

        private static void RefreshFollowedQuestTracker(Character character)
        {
            if (character?.Client == null)
                return;

            try
            {
                ContextRoleplayHandler.SendFollowedQuestsMessage(character.Client, primeCaches: false);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyQuestBridge] Unable to refresh followed quest tracker for character {0}", character.Id);
            }
        }

        /// <summary>
        /// Handles the quest-book abandonment endpoint. The quest id is a
        /// session-owned pseudo-quest id, so a client cannot abandon an
        /// arbitrary slot by guessing a database id.
        /// </summary>
        public static bool TryAbandonSelectedQuest(WorldClient client, ushort questId)
        {
            if (client?.Character == null || !IsBountyQuestId(questId))
                return false;

            int slotId;
            if (!client.BountyQuestSlotIds.TryGetValue(questId, out slotId))
                return false;

            var slot = BountySlotManager.Instance.GetActiveContracts(client.Character)
                .FirstOrDefault(active => active != null && active.Id == slotId);
            if (slot == null)
                return false;

            if (!BountyContractLifecycle.Instance.Abandon(client.Character, BountyAbandonRequest.One(slot.Id)).Success)
                return false;

            ContextRoleplayHandler.HandleQuestListRequestMessage(client, new QuestListRequestMessage());
            Logger.Info("[BountyQuestEndpoint] Character {0} abandoned quest {1} (slot {2})",
                client.Character.Name, questId, slot.Id);
            return true;
        }

        public static bool IsBountyQuestId(int questId)
        {
            return questId >= BOUNTY_QUEST_BASE_ID &&
                   questId < BOUNTY_QUEST_BASE_ID + BOUNTY_QUEST_ID_COUNT;
        }

        /// <summary>
        /// Get quest ID for a bounty slot
        /// </summary>
        public static int GetQuestIdForSlot(int slotId)
        {
            return BOUNTY_QUEST_BASE_ID + NormalizeSlotKey(slotId);
        }

        internal static int GetQuestIdForSlot(WorldClient client, BountySlotRecord slot)
        {
            return BOUNTY_QUEST_BASE_ID + GetSlotKey(client, slot);
        }

        public static int GetStepIdForSlot(int slotId)
        {
            return BOUNTY_QUEST_BASE_ID + NormalizeSlotKey(slotId);
        }

        internal static int GetStepIdForSlot(WorldClient client, BountySlotRecord slot)
        {
            return GetQuestIdForSlot(client, slot);
        }

        public static int GetObjectiveIdForSlot(int slotId)
        {
            // Legacy single-objective: use first target slot
            return GetObjectiveIdForTarget(slotId, 0);
        }

        /// <summary>
        /// Get objective ID for a specific target within a bounty slot.
        /// Public fallback cannot know a WorldClient session, so it uses a compact modulo alias.
        /// </summary>
        public static int GetObjectiveIdForTarget(int slotId, int targetIndex)
        {
            return BOUNTY_OBJECTIVE_BASE_ID + (NormalizeSlotKey(slotId) % BOUNTY_OBJECTIVE_GROUP_COUNT) * MAX_TARGETS_PER_BOUNTY + targetIndex;
        }

        internal static int GetObjectiveIdForTarget(WorldClient client, BountySlotRecord slot, int targetIndex)
        {
            return BOUNTY_OBJECTIVE_BASE_ID + GetObjectiveGroupKey(client, slot) * MAX_TARGETS_PER_BOUNTY + targetIndex;
        }

        /// <summary>
        /// Get reward ID for a bounty slot
        /// Format: 33000 + (slotId % 1000) to avoid collision with quest/step/objective IDs
        /// </summary>
        public static int GetRewardIdForSlot(int slotId)
        {
            return BOUNTY_REWARD_BASE_ID + (NormalizeSlotKey(slotId) % BOUNTY_OBJECTIVE_GROUP_COUNT);
        }

        internal static int GetRewardIdForSlot(WorldClient client, BountySlotRecord slot)
        {
            return BOUNTY_REWARD_BASE_ID + GetObjectiveGroupKey(client, slot);
        }

        internal static uint GetNameI18nIdForSlot(WorldClient client, BountySlotRecord slot)
        {
            return GetNameI18nId(GetSlotKey(client, slot));
        }

        internal static uint GetDescriptionI18nIdForSlot(WorldClient client, BountySlotRecord slot)
        {
            return GetDescriptionI18nId(GetSlotKey(client, slot));
        }

        internal static void SendBountyQuestCategoryOverlays(WorldClient client, IEnumerable<BountySlotRecord> slots)
        {
            if (client == null || slots == null)
                return;

            var groups = slots
                .Where(slot => slot != null)
                .GroupBy(ResolveBountyQuestCategoryId)
                .ToArray();

            if (groups.Length == 0)
                return;

            var items = new List<ClientOverlayService.OverlayItem>();
            var i18nPairs = new Dictionary<uint, string>();

            foreach (var group in groups)
            {
                var firstSlot = group.FirstOrDefault();
                if (firstSlot == null)
                    continue;

                var categoryId = group.Key;
                var categoryKey = ResolveBountyQuestCategoryKey(firstSlot);
                var nameI18nId = GetBountyQuestCategoryNameI18nId(categoryKey);
                var questIds = group
                    .Select(slot => (object)GetQuestIdForSlot(client, slot))
                    .Distinct()
                    .ToArray();

                i18nPairs[nameI18nId] = ResolveBountyQuestCategoryName(firstSlot);

                items.Add(new ClientOverlayService.OverlayItem
                {
                    Id = (uint)categoryId,
                    Obj = new Dictionary<string, object>
                    {
                        { "id", categoryId },
                        { "nameId", nameI18nId },
                        { "order", BOUNTY_QUEST_CATEGORY_ORDER_BASE + Math.Max(0, categoryKey) },
                        { "questIds", questIds }
                    }
                });
            }

            if (i18nPairs.Count > 0)
                ClientOverlayService.Instance.SendI18nPairs(client, i18nPairs);

            if (items.Count > 0)
                ClientOverlayService.Instance.SendOverlayDirect(client, "QuestCategory", items);
        }

        private static int NormalizeSlotKey(int slotId)
        {
            var key = slotId % BOUNTY_QUEST_ID_COUNT;
            return key < 0 ? key + BOUNTY_QUEST_ID_COUNT : key;
        }

        private static int GetSlotKey(WorldClient client, BountySlotRecord slot)
        {
            if (slot == null)
                return 0;

            if (client == null)
                return NormalizeSlotKey(slot.Id);

            int questId;
            if (client.BountySlotQuestIds.TryGetValue(slot.Id, out questId))
                return questId - BOUNTY_QUEST_BASE_ID;

            var preferredQuestId = BOUNTY_QUEST_BASE_ID + NormalizeSlotKey(slot.Id);
            if (!client.BountyQuestSlotIds.ContainsKey(preferredQuestId) &&
                !client.RetiredBountyQuestIds.Contains(preferredQuestId))
                return RegisterBountyQuestId(client, slot.Id, preferredQuestId);

            for (int key = 0; key < BOUNTY_QUEST_ID_COUNT; key++)
            {
                var candidateQuestId = BOUNTY_QUEST_BASE_ID + key;
                if (!client.BountyQuestSlotIds.ContainsKey(candidateQuestId) &&
                    !client.RetiredBountyQuestIds.Contains(candidateQuestId))
                    return RegisterBountyQuestId(client, slot.Id, candidateQuestId);
            }

            Logger.Warn("[BountyQuestBridge] Exhausted session bounty quest ids for character {0}; reusing preferred quest id {1}",
                client.Character != null ? client.Character.Name : "unknown", preferredQuestId);
            return RegisterBountyQuestId(client, slot.Id, preferredQuestId);
        }

        private static int RegisterBountyQuestId(WorldClient client, int slotId, int questId)
        {
            client.BountySlotQuestIds[slotId] = questId;
            client.BountyQuestSlotIds[questId] = slotId;
            return questId - BOUNTY_QUEST_BASE_ID;
        }

        private static int GetObjectiveGroupKey(WorldClient client, BountySlotRecord slot)
        {
            if (slot == null)
                return 0;

            if (client == null)
                return NormalizeSlotKey(slot.Id) % BOUNTY_OBJECTIVE_GROUP_COUNT;

            int groupKey;
            if (client.BountySlotObjectiveGroupIds.TryGetValue(slot.Id, out groupKey))
                return groupKey;

            var preferredGroupKey = NormalizeSlotKey(slot.Id) % BOUNTY_OBJECTIVE_GROUP_COUNT;
            if (!client.BountyObjectiveGroupSlotIds.ContainsKey(preferredGroupKey) &&
                !client.RetiredBountyObjectiveGroupIds.Contains(preferredGroupKey))
                return RegisterBountyObjectiveGroupKey(client, slot.Id, preferredGroupKey);

            for (int key = 0; key < BOUNTY_OBJECTIVE_GROUP_COUNT; key++)
            {
                if (!client.BountyObjectiveGroupSlotIds.ContainsKey(key) &&
                    !client.RetiredBountyObjectiveGroupIds.Contains(key))
                    return RegisterBountyObjectiveGroupKey(client, slot.Id, key);
            }

            Logger.Warn("[BountyQuestBridge] Exhausted safe bounty objective ids for character {0}; reusing group {1}",
                client.Character != null ? client.Character.Name : "unknown", preferredGroupKey);
            return RegisterBountyObjectiveGroupKey(client, slot.Id, preferredGroupKey);
        }

        private static int RegisterBountyObjectiveGroupKey(WorldClient client, int slotId, int groupKey)
        {
            client.BountySlotObjectiveGroupIds[slotId] = groupKey;
            client.BountyObjectiveGroupSlotIds[groupKey] = slotId;
            return groupKey;
        }

        private static uint GetNameI18nId(int slotKey)
        {
            return BOUNTY_I18N_BASE_ID + (uint)(slotKey * 2);
        }

        private static uint GetDescriptionI18nId(int slotKey)
        {
            return GetNameI18nId(slotKey) + 1;
        }

        private static int ResolveBountyQuestCategoryId(BountySlotRecord slot)
        {
            return BOUNTY_QUEST_CATEGORY_BASE_ID + ResolveBountyQuestCategoryKey(slot);
        }

        private static int ResolveBountyQuestCategoryKey(BountySlotRecord slot)
        {
            if (slot == null)
                return 0;

            // SOLOFUS: world-scope (city board) contracts are categorized by their
            // destination area, not the recruiting city.
            var areaId = BountyReputationService.ResolveAreaId(slot.EffectiveSubAreaId);
            if (areaId > 0)
                return areaId;

            return Math.Max(0, slot.EffectiveSubAreaId);
        }

        private static uint GetBountyQuestCategoryNameI18nId(int categoryKey)
        {
            return BOUNTY_CATEGORY_I18N_BASE_ID + (uint)Math.Max(0, categoryKey);
        }

        private static string ResolveBountyQuestCategoryName(BountySlotRecord slot)
        {
            if (slot == null)
                return "Contrats";

            var subArea = World.Instance.GetSubArea(slot.EffectiveSubAreaId);
            var areaName = subArea?.Area?.Name;
            if (!string.IsNullOrWhiteSpace(areaName) && !LooksLikeMissingLocalization(areaName))
                return areaName;

            var subAreaName = subArea?.Record?.Name;
            return string.IsNullOrWhiteSpace(subAreaName) || LooksLikeMissingLocalization(subAreaName)
                ? "Contrats"
                : subAreaName;
        }

        private static void SendBountyI18n(WorldClient client, BountySlotRecord slot, uint nameI18nId, uint descI18nId)
        {
            var targets = slot.Targets;

            string description;
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
            {
                description = $"Trouver et abattre {GetPvpTargetName(slot)} dans {GetPvpTargetSubAreaName(slot)} pour accomplir cette traque.";
            }
            else if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum1v1)
            {
                description = "Gagner un Kolizeum 1v1 pour accomplir cette prime de guerre.";
            }
            else if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum3v3)
            {
                description = "Gagner un Kolizeum 3v3 pour accomplir cette prime de guerre.";
            }
            else
            {
                // Build description with all targets
                var targetDescriptions = new List<string>();
                foreach (var target in targets)
                {
                    var targetName = GetTargetName(slot, target.MonsterId);
                    targetDescriptions.Add($"{target.TargetCount}x {targetName}");
                }

                var action = GetDescriptionAction(slot);
                var noun = slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters ? "cibles" : "objets";
                description = targets.Count > 1
                    ? $"{action} les {noun} suivantes pour accomplir ce contrat : {string.Join(", ", targetDescriptions)}."
                    : $"{action} {targetDescriptions.FirstOrDefault()} pour accomplir ce contrat.";
            }

            // Send I18n for quest name and description
            var i18nPairs = new Dictionary<uint, string>
            {
                { nameI18nId, BuildQuestName(slot) },
                { descI18nId, description }
            };
            ClientOverlayService.Instance.SendI18nPairs(client, i18nPairs);
        }

        internal static string BuildQuestName(BountySlotRecord slot)
        {
            if (slot == null)
                return "Contrat de prime";

            if (slot.IsHuntingSeries)
            {
                var fromTargets = FormatBountyTargetTitle(slot);
                if (!string.IsNullOrWhiteSpace(fromTargets))
                    return NormalizeQuestTitle(fromTargets);
            }

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters &&
                !LooksLikeLegacyObjectiveTitle(slot.DisplayName) &&
                !LooksLikeMissingLocalization(slot.DisplayName))
            {
                return NormalizeQuestTitle(slot.DisplayName);
            }

            return NormalizeQuestTitle(BountySlotManager.BuildContractTitle(slot.ObjectiveTypeEnum, slot.Rarity,
                GetQuestScopeLabel(slot.ObjectiveTypeEnum, slot.EffectiveSubAreaId)));
        }

        private static string FormatBountyTargetTitle(BountySlotRecord slot)
        {
            if (slot?.Targets == null || slot.Targets.Count == 0)
                return null;

            var parts = slot.Targets
                .Where(target => target != null && target.MonsterId > 0)
                .Select(target => target.TargetCount + "x " + GetTargetName(slot, target.MonsterId))
                .ToArray();
            return parts.Length == 0 ? null : string.Join(" + ", parts);
        }

        private static string NormalizeQuestTitle(string title)
        {
            return (title ?? string.Empty)
                .Replace("[Epique]", "[Épique]")
                .Replace("[Legendaire]", "[Légendaire]")
                .Replace("Requisition de ressources", "Réquisition de ressources");
        }

        private static bool LooksLikeLegacyObjectiveTitle(string displayName)
        {
            return string.IsNullOrWhiteSpace(displayName) ||
                   displayName.IndexOf("x ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   displayName.IndexOf(":", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LooksLikeMissingLocalization(string displayName)
        {
            return !string.IsNullOrWhiteSpace(displayName) &&
                   (displayName.IndexOf("((not found))", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    displayName.IndexOf("(not found)", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string GetQuestScopeLabel(BountyObjectiveType objectiveType, int subAreaId)
        {
            var scopeLabel = objectiveType == BountyObjectiveType.DefeatMonsters
                ? GetQuestSubAreaScopeLabel(subAreaId)
                : BountySlotManager.GetBountyZoneScopeLabel(subAreaId);

            return LooksLikeMissingLocalization(scopeLabel) ? string.Empty : scopeLabel;
        }

        private static string GetQuestSubAreaScopeLabel(int subAreaId)
        {
            var subArea = World.Instance.GetSubArea(subAreaId);
            var name = subArea?.Record?.Name;
            return string.IsNullOrWhiteSpace(name) || LooksLikeMissingLocalization(name)
                ? string.Empty
                : $"({name})";
        }

        private static void SendBountyQuestOverlay(WorldClient client, BountySlotRecord slot, int questId, uint nameI18nId)
        {
            var questData = new Dictionary<string, object>
            {
                { "id", questId },
                { "nameId", nameI18nId },
                { "stepIds", new object[] { questId } },
                { "categoryId", ResolveBountyQuestCategoryId(slot) },
                { "repeatType", 0 },
                { "repeatLimit", 0 },
                { "isDungeonQuest", slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon },
                { "levelMin", 1 },
                { "levelMax", 200 },
                { "isPartyQuest", false },
                { "startCriterion", "" },
                { "followable", true }
            };

            var items = new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem { Id = (uint)questId, Obj = questData }
            };

            ClientOverlayService.Instance.SendOverlayDirect(client, "Quests", items);
        }

        private static void SendBountyQuestStepOverlay(WorldClient client, BountySlotRecord slot, int stepId, uint nameI18nId, uint descI18nId, List<int> objectiveIds, int rewardId)
        {
            var stepData = new Dictionary<string, object>
            {
                { "id", stepId },
                { "questId", stepId },
                { "nameId", nameI18nId },
                { "descriptionId", descI18nId },
                { "dialogId", 0 },
                { "optimalLevel", 1 },
                { "duration", 0.0 },
                { "objectiveIds", objectiveIds.Cast<object>().ToArray() },
                { "rewardsIds", new object[] { rewardId } }
            };

            var items = new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem { Id = (uint)stepId, Obj = stepData }
            };

            ClientOverlayService.Instance.SendOverlayDirect(client, "QuestSteps", items);
        }

        /// <summary>
        /// Send QuestStepRewards overlay with the treasure item for this bounty
        /// </summary>
        private static void SendBountyQuestRewardsOverlay(WorldClient client, BountySlotRecord slot, int stepId, int rewardId)
        {
            var treasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(slot.Rarity);
            var completionReward = BountyCompletionRewardService.CalculateReward(client.Character, slot);

            var rewardData = new Dictionary<string, object>
            {
                { "id", rewardId },
                { "stepId", stepId },
                { "levelMin", -1 },
                { "levelMax", -1 },
                { "kamasRatio", 0 },
                { "experienceRatio", 0 },
                { "kamasScaleWithPlayerLevel", false },
                { "itemsReward", new object[][] { new object[] { treasureItemId, 1 } } },
                { "emotesReward", new object[0] },
                { "jobsReward", new object[0] },
                { "spellsReward", new object[0] },
                { "titlesReward", new object[0] },
                { "resolvedKamasReward", (double)completionReward.Kamas },
                { "resolvedExperienceReward", (double)completionReward.Experience }
            };

            var items = new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem { Id = (uint)rewardId, Obj = rewardData }
            };

            ClientOverlayService.Instance.SendOverlayDirect(client, "QuestStepRewards", items);

            Logger.Debug("[BountyQuestBridge] Sent reward overlay: RewardId={0}, TreasureItemId={1}, Rarity={2}",
                rewardId, treasureItemId, slot.Rarity);
        }

        /// <summary>
        /// Send QuestObjectives overlay for ALL targets (multi-target aware)
        /// </summary>
        private static void SendBountyQuestObjectivesOverlay(WorldClient client, BountySlotRecord slot, List<int> objectiveIds, int stepId)
        {
            var objectiveTypeId = ResolveQuestObjectiveTypeId(slot.ObjectiveTypeEnum);

            var targets = slot.Targets;
            var items = new List<ClientOverlayService.OverlayItem>();

            for (int i = 0; i < targets.Count && i < objectiveIds.Count; i++)
            {
                var target = targets[i];
                var objectiveId = objectiveIds[i];

                var objectiveData = new Dictionary<string, object>
                {
                    { "id", objectiveId },
                    { "stepId", stepId },
                    { "typeId", objectiveTypeId },
                    { "dialogId", 0 },
                    { "mapIds", new object[0] },
                    { "parameters", BuildObjectiveParameters(slot, target.MonsterId, target.TargetCount) },
                    { "displayText", GetObjectiveDisplayText(slot, target) },
                    { "dialogParams", GetObjectiveDialogParams(slot, target) }
                };

                items.Add(new ClientOverlayService.OverlayItem { Id = (uint)objectiveId, Obj = objectiveData });
            }

            ClientOverlayService.Instance.SendOverlayDirect(client, "QuestObjectives", items);
        }

        internal static int ResolveQuestObjectiveTypeId(BountyObjectiveType objectiveType)
        {
            switch (objectiveType)
            {
                case BountyObjectiveType.HarvestItems:
                    return (int)QuestObjectiveTypeEnum.HARVEST_ITEM;
                case BountyObjectiveType.CraftItems:
                    return (int)QuestObjectiveTypeEnum.CRAFT_ITEM;
                case BountyObjectiveType.DefeatDungeon:
                    return (int)QuestObjectiveTypeEnum.NONE;
                case BountyObjectiveType.PvpHunt:
                    return (int)QuestObjectiveTypeEnum.NONE;
                case BountyObjectiveType.PvpKolizeum1v1:
                case BountyObjectiveType.PvpKolizeum3v3:
                    return (int)QuestObjectiveTypeEnum.NONE;
                case BountyObjectiveType.DefeatMonsters:
                    return (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS;
                default:
                    return (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS;
            }
        }

        private static Dictionary<string, object> BuildObjectiveParameters(BountySlotRecord slot, int parameter0, int parameter1)
        {
            return new Dictionary<string, object>
            {
                { "numParams", 2 },
                { "parameter0", parameter0 },
                { "parameter1", parameter1 },
                { "parameter2", 0 },
                { "parameter3", 0 },
                { "parameter4", 0 },
                { "dungeonOnly", slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon }
            };
        }

        internal static string GetObjectiveDisplayText(BountySlotRecord slot, BountyTarget target)
        {
            switch (slot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                    return "Récolter #2 #1";
                case BountyObjectiveType.CraftItems:
                    return "Fabriquer #2 #1";
                case BountyObjectiveType.DefeatDungeon:
                    return $"Terminer {GetDungeonNameForDisplay(target.MonsterId)}";
                case BountyObjectiveType.PvpHunt:
                    return "Trouver et abattre #1 dans #2";
                case BountyObjectiveType.PvpKolizeum1v1:
                    return "Gagner un Kolizeum 1v1";
                case BountyObjectiveType.PvpKolizeum3v3:
                    return "Gagner un Kolizeum 3v3";
                default:
                    return "Eliminer #2 #1";
            }
        }

        /// <summary>
        /// Dialog params used by the QuestObjective OVERLAY (the template the client
        /// caches for the grimoire). Format: [name, count] for monster/harvest/craft,
        /// [dungeonName] for dungeons. The displayText built by GetObjectiveDisplayText
        /// uses exactly these placeholders (#1 = name, #2 = count), so the live state
        /// (QuestStepInfoMessage) MUST reuse the same array — see BuildLiveDialogParams.
        /// </summary>
        internal static object[] GetObjectiveDialogParams(BountySlotRecord slot, BountyTarget target)
        {
            return BuildLiveDialogParams(slot, target).Cast<object>().ToArray();
        }

        /// <summary>
        /// Dialog params used by the live <see cref="QuestStepInfoMessage"/>.
        /// Must stay in sync with <see cref="GetObjectiveDisplayText"/> placeholders
        /// (and with the overlay's <see cref="GetObjectiveDialogParams"/>).
        ///
        /// Uses <c>{chatmonster,id}</c> / <c>{item,id}</c> tags so the grimoire
        /// renders clickable hyperlinks. The client resolves those through the D2O
        /// cache or overlay cache — a monster NOT in either cache shows "[null]".
        /// That is a DATA issue (missing D2O entry or missing overlay), not a format
        /// issue; fix the data, not the tag.
        ///
        /// The objective's current/total progress is delivered separately through
        /// <c>CurCompletion</c>/<c>MaxCompletion</c>, not via this array.
        /// </summary>
        internal static string[] BuildLiveDialogParams(BountySlotRecord slot, BountyTarget target)
        {
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon)
                return new[] { GetDungeonNameForDisplay(target.MonsterId) };

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
                return new[] { GetPvpTargetName(slot), GetPvpTargetSubAreaName(slot) };

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum1v1 ||
                slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum3v3)
                return new string[0];

            // Bail out gracefully when targets are corrupted (monsterId=0 —
            // happens when TargetsJson was nuked during a migration or save
            // cycle).  The AcceptContract auto-heal will fix new acceptances;
            // for already-active slots we fall back to a readable placeholder.
            if (target.MonsterId <= 0)
            {
                Logger.Warn("[BountyQuestBridge] Slot {0} target has monsterId={1} — corrupted target, using placeholder",
                    slot.Id, target.MonsterId);
                return new[] { "???", (target.TargetCount > 0 ? target.TargetCount : 1).ToString() };
            }

            string name;
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatMonsters)
            {
                name = "{chatmonster," + target.MonsterId + "}";
            }
            else if (slot.ObjectiveTypeEnum == BountyObjectiveType.HarvestItems ||
                     slot.ObjectiveTypeEnum == BountyObjectiveType.CraftItems)
            {
                name = "{item," + target.MonsterId + "}";
            }
            else
                name = GetTargetName(slot, target.MonsterId) ?? $"#{target.MonsterId}";

            return new[] { name, target.TargetCount.ToString() };
        }

        private static string GetDungeonNameForDisplay(int dungeonId)
        {
            var dungeons = BountySlotManager.Instance.GetAllDungeons();
            var dungeon = dungeons?.FirstOrDefault(d => d.Id == dungeonId);
            if (dungeon != null && dungeon.NameId > 0)
            {
                var name = TextManager.Instance.GetText(dungeon.NameId);
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
            return $"Donjon #{dungeonId}";
        }

        private static string GetBreedDisplayName(int breedId)
        {
            var breed = Stump.Server.WorldServer.Game.Breeds.BreedManager.Instance?.GetBreed(breedId);
            return breed?.LongName ?? breed?.ShortName ?? $"Classe #{breedId}";
        }

        private static string GetDescriptionAction(BountySlotRecord slot)
        {
            switch (slot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                    return "Récolter";
                case BountyObjectiveType.CraftItems:
                    return "Fabriquer";
                case BountyObjectiveType.DefeatDungeon:
                    return "Terminer le donjon";
                case BountyObjectiveType.PvpHunt:
                    return "Vaincre";
                case BountyObjectiveType.PvpKolizeum1v1:
                case BountyObjectiveType.PvpKolizeum3v3:
                    return "Gagner";
                default:
                    return "Eliminer";
            }
        }

        private static string GetTargetName(BountySlotRecord slot, int targetId)
        {
            if (slot.ObjectiveTypeEnum == BountyObjectiveType.HarvestItems ||
                slot.ObjectiveTypeEnum == BountyObjectiveType.CraftItems)
            {
                try
                {
                    var item = ItemManager.Instance?.TryGetTemplate(targetId);
                    var itemName = ResolveLocalizedTargetName(item?.NameId ?? 0);
                    return string.IsNullOrWhiteSpace(itemName)
                        ? $"Item #{targetId}"
                        : itemName;
                }
                catch
                {
                    return $"Item #{targetId}";
                }
            }

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.DefeatDungeon)
                return GetDungeonNameForDisplay(targetId);

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt)
                return GetPvpTargetName(slot);

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum1v1)
                return "Kolizeum 1v1";

            if (slot.ObjectiveTypeEnum == BountyObjectiveType.PvpKolizeum3v3)
                return "Kolizeum 3v3";

            try
            {
                var monsterTemplate = MonsterManager.Instance?.GetTemplate(targetId);
                var monsterName = ResolveLocalizedTargetName(monsterTemplate?.NameId ?? 0);
                return string.IsNullOrWhiteSpace(monsterName)
                    ? $"Monstre #{targetId}"
                    : monsterName;
            }
            catch
            {
                // MonsterManager not fully initialized (e.g. unit-test host without a booted worldserver).
                // Fall back to a placeholder so the grimoire still renders something
                // instead of throwing and breaking the live quest message.
                return $"Monstre #{targetId}";
            }
        }

        internal static string ResolveLocalizedTargetName(uint nameId)
        {
            if (nameId == 0 || TextManager.Instance == null)
                return null;

            var french = TextEncodingRepair.NormalizeVisibleText(
                TextManager.Instance.GetText(nameId, Languages.French));
            if (!LooksLikeMissingLocalization(french))
                return french;

            var english = TextEncodingRepair.NormalizeVisibleText(
                TextManager.Instance.GetText(nameId, Languages.English));
            return LooksLikeMissingLocalization(english) ? null : english;
        }

        private static string GetPvpTargetName(BountySlotRecord slot)
        {
            var pendingName = slot?.PendingPvpTarget?.TargetName;
            if (!string.IsNullOrWhiteSpace(pendingName))
                return pendingName;

            if (slot != null && slot.Id > 0)
            {
                try
                {
                    var recordName = BountyPvpTargetManager.GetTargetForSlot(slot.Id)?.TargetName;
                    if (!string.IsNullOrWhiteSpace(recordName))
                        return recordName;
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex, "[BountyQuestBridge] Unable to resolve PVP target name for slot {0}", slot.Id);
                }
            }

            var target = slot?.Targets?.FirstOrDefault();
            return target != null ? GetBreedDisplayName(target.MonsterId) : "Cible inconnue";
        }

        private static string GetPvpTargetSubAreaName(BountySlotRecord slot)
        {
            var targetMapId = slot?.PendingPvpTarget?.TargetMapId ?? 0;
            if (targetMapId <= 0 && slot != null && slot.Id > 0)
            {
                try
                {
                    targetMapId = BountyPvpTargetManager.GetTargetForSlot(slot.Id)?.TargetMapId ?? 0;
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex, "[BountyQuestBridge] Unable to resolve PVP target map for slot {0}", slot.Id);
                }
            }

            if (targetMapId > 0)
            {
                var targetMap = World.Instance.GetMap(targetMapId);
                var targetSubAreaName = targetMap?.SubArea?.Record?.Name;
                if (!string.IsNullOrWhiteSpace(targetSubAreaName))
                    return targetSubAreaName;
            }

            var subAreaName = World.Instance.GetSubArea(slot?.SubAreaId ?? 0)?.Record?.Name;
            return string.IsNullOrWhiteSpace(subAreaName) ? $"Sous-zone #{slot?.SubAreaId ?? 0}" : subAreaName;
        }

        private static void SendBountyQuestObjectiveTypeOverlay(WorldClient client)
        {
            var typeIds = new[]
            {
                (int)QuestObjectiveTypeEnum.NONE,
                (int)QuestObjectiveTypeEnum.DEFEAT_MONSTERS,
                (int)QuestObjectiveTypeEnum.CRAFT_ITEM,
                (int)QuestObjectiveTypeEnum.HARVEST_ITEM
            };

            var items = new List<ClientOverlayService.OverlayItem>();
            foreach (var typeId in typeIds)
            {
                items.Add(new ClientOverlayService.OverlayItem
                {
                    Id = (uint)typeId,
                    Obj = new Dictionary<string, object>
                    {
                        { "id", typeId },
                        { "nameId", 0 }
                    }
                });
            }

            ClientOverlayService.Instance.SendOverlayDirect(client, "QuestObjectiveTypes", items);
        }
    }
}

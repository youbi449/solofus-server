using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Tinsel;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyReputationProgress
    {
        public BountyReputationProgress(int characterId, int areaId, int reputationXp, int contractsCompleted, int freeRefreshCredits, int lastRewardedRank = 0)
        {
            CharacterId = characterId;
            AreaId = areaId;
            ReputationXp = Math.Max(0, reputationXp);
            ContractsCompleted = Math.Max(0, contractsCompleted);
            FreeRefreshCredits = Math.Max(0, Math.Min(BountyReputationService.MaxFreeRefreshCredits, freeRefreshCredits));
            LastRewardedRank = Math.Max(0, Math.Min(BountyReputationService.MaxRank, lastRewardedRank));
            Rank = BountyReputationService.GetRankForXp(ReputationXp);
            CurrentRankXp = BountyReputationService.GetXpForRank(Rank);
            NextRankXp = BountyReputationService.GetXpForRank(Rank + 1);
        }

        public int CharacterId { get; }
        public int AreaId { get; }
        public int ReputationXp { get; }
        public int ContractsCompleted { get; }
        public int FreeRefreshCredits { get; }
        public int LastRewardedRank { get; }
        public int Rank { get; }
        public int CurrentRankXp { get; }
        public int NextRankXp { get; }
        public bool IsMaxRank => Rank >= BountyReputationService.MaxRank;
        public int EliteProgress => ContractsCompleted % BountyReputationService.EliteContractInterval;

        public string FormatProgress()
        {
            return IsMaxRank
                ? string.Format("rang {0} (max)", Rank)
                : string.Format("rang {0} - {1}/{2}", Rank, ReputationXp - CurrentRankXp, NextRankXp - CurrentRankXp);
        }
    }

    public static class BountyReputationService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public const int InitialFreeRefreshCredits = 1;
        public const int MaxFreeRefreshCredits = 3;
        public const int EliteContractInterval = 10;
        public const int MixedBoardReputationBonusPercent = 10;
        public const int CraftReputationBonusPercent = 100;

        private static readonly int[] RankThresholds =
        {
            0, 80, 200, 380, 650, 1050, 1600, 2300, 3200, 4400, 6000
        };

        private static readonly BountyRarityWeights[] RarityWeightsByRank =
        {
            new BountyRarityWeights(85, 15, 0, 0),
            new BountyRarityWeights(80, 20, 0, 0),
            new BountyRarityWeights(72, 24, 4, 0),
            new BountyRarityWeights(65, 28, 7, 0),
            new BountyRarityWeights(58, 32, 10, 0),
            new BountyRarityWeights(52, 34, 13, 1),
            new BountyRarityWeights(46, 36, 16, 2),
            new BountyRarityWeights(40, 37, 20, 3),
            new BountyRarityWeights(34, 38, 23, 5),
            new BountyRarityWeights(27, 39, 25, 9),
            new BountyRarityWeights(20, 40, 25, 15)
        };

        public static int MaxRank => RankThresholds.Length - 1;

        public static void EnsureTable()
        {
            ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_zone_reputations (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    CharacterId INT NOT NULL,
    AreaId INT NOT NULL,
    ReputationXp INT NOT NULL DEFAULT 0,
    ContractsCompleted INT NOT NULL DEFAULT 0,
    FreeRefreshCredits INT NOT NULL DEFAULT 1,
    InitialFreeRefreshGranted TINYINT NOT NULL DEFAULT 1,
    LastRewardedRank INT NOT NULL DEFAULT 0,
    UpdatedAt DATETIME NOT NULL,
    UNIQUE KEY uniq_bounty_zone_reputation (CharacterId, AreaId),
    INDEX idx_bounty_zone_reputation_character (CharacterId),
    INDEX idx_bounty_zone_reputation_area (AreaId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));

            EnsureColumn("LastRewardedRank", "INT NOT NULL DEFAULT 0 AFTER FreeRefreshCredits");
            EnsureColumn("InitialFreeRefreshGranted", "TINYINT NOT NULL DEFAULT 0 AFTER FreeRefreshCredits");
            GrantMissingInitialFreeRefreshCredits();
        }

        public static BountyReputationProgress GetProgress(Character character, int subAreaId)
        {
            if (character == null)
                return new BountyReputationProgress(0, 0, 0, 0, 0);

            return GetProgress(character.Id, ResolveAreaId(subAreaId));
        }

        public static BountyReputationProgress GetProgress(int characterId, int areaId)
        {
            if (characterId <= 0 || areaId <= 0)
                return new BountyReputationProgress(characterId, areaId, 0, 0, 0);

            var record = LoadRecord(characterId, areaId);
            return new BountyReputationProgress(characterId, areaId,
                record?.ReputationXp ?? 0,
                record?.ContractsCompleted ?? 0,
                record?.FreeRefreshCredits ?? InitialFreeRefreshCredits,
                record?.LastRewardedRank ?? 0);
        }

        public static int GetRank(Character character, int subAreaId)
        {
            return GetProgress(character, subAreaId).Rank;
        }

        public static int GetRank(int characterId, int areaId)
        {
            return GetProgress(characterId, areaId).Rank;
        }

        public static int GetRankForXp(int xp)
        {
            var safeXp = Math.Max(0, xp);
            for (var rank = RankThresholds.Length - 1; rank >= 0; rank--)
            {
                if (safeXp >= RankThresholds[rank])
                    return rank;
            }

            return 0;
        }

        public static int GetXpForRank(int rank)
        {
            if (rank <= 0)
                return RankThresholds[0];

            if (rank >= RankThresholds.Length)
                return RankThresholds[RankThresholds.Length - 1];

            return RankThresholds[rank];
        }

        public static int GetXpReward(BountySlotRecord contract, int zoneLevel = 0)
        {
            if (contract == null)
                return 0;

            var xp = GetBaseXp(contract.Rarity);
            switch (contract.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                case BountyObjectiveType.CraftItems:
                    xp += 15;
                    break;
                case BountyObjectiveType.DefeatDungeon:
                    xp += 55;
                    break;
            }

            if (zoneLevel > 0)
                xp = (int)Math.Floor(xp * GetZoneReputationMultiplier(zoneLevel));

            if (contract.ObjectiveTypeEnum == BountyObjectiveType.CraftItems)
                xp = (int)Math.Floor(xp * (1.0d + CraftReputationBonusPercent / 100.0d));

            if (contract.BoardMode == BountyBoardMode.Mixed)
                xp = (int)Math.Floor(xp * (1.0d + MixedBoardReputationBonusPercent / 100.0d));

            return xp;
        }

        public static BountyReputationProgress RecordCompletion(Character character, BountySlotRecord contract, bool sendOverlay = true)
        {
            if (character == null || contract == null)
                return null;

            // SOLOFUS: world-scope (city board) contracts carry their destination in
            // ScopeSubAreaId — zone reputation follows the destination area.
            var areaId = ResolveAreaId(contract.EffectiveSubAreaId);
            if (areaId <= 0)
                return null;

            var zoneLevel = ResolveZoneLevel(contract);
            var xp = GetXpReward(contract, zoneLevel);
            if (xp <= 0)
                return GetProgress(character.Id, areaId);

            var record = LoadOrCreateRecord(character.Id, areaId);
            var oldRank = GetRankForXp(record.ReputationXp);
            record.ReputationXp += xp;
            record.ContractsCompleted++;
            var newRank = GetRankForXp(record.ReputationXp);
            SaveRecord(record);

            if (newRank > oldRank)
                GrantPendingRankRewards(character, record, oldRank, newRank);

            if (sendOverlay)
                SendCurrentZoneUiOverlay(character);
            return new BountyReputationProgress(character.Id, areaId,
                record.ReputationXp,
                record.ContractsCompleted,
                record.FreeRefreshCredits,
                record.LastRewardedRank);
        }

        public static BountyReputationProgress AddXp(Character character, int subAreaId, int xp)
        {
            if (character == null)
                return null;

            var areaId = ResolveAreaId(subAreaId);
            if (areaId <= 0)
                return null;

            if (xp <= 0)
                return GetProgress(character.Id, areaId);

            var record = LoadOrCreateRecord(character.Id, areaId);
            var oldRank = GetRankForXp(record.ReputationXp);
            record.ReputationXp = Math.Max(0, record.ReputationXp + xp);
            var newRank = GetRankForXp(record.ReputationXp);
            SaveRecord(record);

            if (newRank > oldRank)
                GrantPendingRankRewards(character, record, oldRank, newRank);

            SendCurrentZoneUiOverlay(character);
            return GetProgress(character.Id, areaId);
        }

        public static BountyReputationProgress Reset(Character character, int subAreaId)
        {
            if (character == null)
                return null;

            var areaId = ResolveAreaId(subAreaId);
            if (areaId <= 0)
                return null;

            ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_zone_reputations WHERE CharacterId = @0 AND AreaId = @1",
                character.Id,
                areaId));

            return GetProgress(character.Id, areaId);
        }

        public static bool TryConsumeFreeRefreshCredit(Character character, int subAreaId, bool sendOverlay = true)
        {
            if (character == null)
                return false;

            var areaId = ResolveAreaId(subAreaId);
            if (areaId <= 0)
                return false;

            var record = LoadOrCreateRecord(character.Id, areaId);
            if (record == null || record.FreeRefreshCredits <= 0)
                return false;

            record.FreeRefreshCredits--;
            SaveRecord(record);
            if (sendOverlay)
                SendCurrentZoneUiOverlay(character);
            return true;
        }

        public static BountyRarity RollRarity(Random rng, int rank)
        {
            var weights = GetRarityWeights(rank);
            var roll = rng.Next(100);
            if (roll < weights.Common) return BountyRarity.Common;
            roll -= weights.Common;
            if (roll < weights.Rare) return BountyRarity.Rare;
            roll -= weights.Rare;
            if (roll < weights.Epic) return BountyRarity.Epic;
            return BountyRarity.Legendary;
        }

        public static BountyRarityWeights GetRarityWeights(int rank)
        {
            var safeRank = Math.Max(0, Math.Min(MaxRank, rank));
            return RarityWeightsByRank[safeRank];
        }

        public static int GetRewardBonusPercent(int rank)
        {
            if (rank >= 9)
                return 10;
            if (rank >= 3)
                return 5;
            return 0;
        }

        public static double GetRewardMultiplier(int rank)
        {
            return 1.0d + (GetRewardBonusPercent(rank) / 100.0d);
        }

        public static long ApplyRewardBonus(long value, int rank)
        {
            return value <= 0 ? 0 : (long)Math.Floor(value * GetRewardMultiplier(rank));
        }

        public static ulong ApplyRewardBonus(ulong value, int rank)
        {
            return value == 0 ? 0 : (ulong)Math.Floor(value * GetRewardMultiplier(rank));
        }

        public static int GetBoardSlotCount(int rank)
        {
            return rank >= 6 ? BountySlotManager.SLOTS_PER_ZONE : BountySlotManager.SLOTS_PER_ZONE - 1;
        }

        public static bool HasRareBoardGuarantee(int rank) => rank >= 5;
        public static bool HasPeriodicEpicGuarantee(int rank) => rank >= 7;
        public static bool HasEpicMilestoneGuarantee(int rank) => rank >= 8;
        public static bool HasPeriodicLegendaryGuarantee(int rank) => rank >= 10;

        public static string GetUnlockFlags(int rank)
        {
            var flags = GetUnlocksUpToRank(rank).ToList();
            return flags.Count == 0 ? "aucun" : string.Join(", ", flags);
        }

        public static void SendUiOverlay(Character character)
        {
            if (character?.Client == null)
                return;

            SendUiOverlay(character.Client);
        }

        public static void SendUiOverlay(WorldClient client)
        {
            SendUiOverlay(client, includeAllKnownZones: true, includeAreaAlias: true);
        }

        public static void SendCurrentZoneUiOverlay(Character character)
        {
            if (character?.Client == null)
                return;

            SendCurrentZoneUiOverlay(character.Client);
        }

        public static void SendCurrentZoneUiOverlay(WorldClient client)
        {
            SendUiOverlay(client, includeAllKnownZones: false, includeAreaAlias: false);
        }

        private static void SendUiOverlay(WorldClient client, bool includeAllKnownZones, bool includeAreaAlias)
        {
            try
            {
                var character = client?.Character;
                var subArea = character?.Map?.SubArea;
                if (client == null || !client.Connected || character == null || subArea == null || character.Client != client)
                    return;

                BountyCampaign.SendTitleOverlay(client);
                Stump.Server.WorldServer.Game.Jobs.LowLevelRecipeOverrides.SendOverlay(client);
                var payload = BuildUiOverlayPayload(character, subArea.Id, includeAllKnownZones);
                var ids = BuildUiOverlayTargetIds(subArea.Id, subArea.Area?.Id ?? 0, includeAreaAlias);

                var items = ids.Select(id => new ClientOverlayService.OverlayItem
                {
                    Id = id,
                    Obj = payload
                }).ToList();

                ClientOverlayService.Instance.SendOverlayDirect(client, "BountyReputation", items);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Could not send bounty reputation UI overlay");
            }
        }

        internal static HashSet<uint> BuildUiOverlayTargetIds(int subAreaId, int areaId, bool includeAreaAlias)
        {
            var ids = new HashSet<uint>();
            if (subAreaId > 0)
                ids.Add((uint)subAreaId);
            if (includeAreaAlias && areaId > 0)
                ids.Add((uint)areaId);
            return ids;
        }

        private static Dictionary<string, object> BuildUiOverlayPayload(Character character, int subAreaId, bool includeAllKnownZones)
        {
            var areaId = ResolveAreaId(subAreaId);
            var characterId = character?.Id ?? 0;
            var havenBagChestProgress = BuildHavenBagChestProgressPayload(
                BountyContractCompletionService.CountTotal(characterId));

            if (!includeAllKnownZones)
            {
                var selectedOnly = BuildUiOverlayZonePayload(character, subAreaId, areaId, true, true);
                var compactPayload = new Dictionary<string, object>(selectedOnly);
                compactPayload["zones"] = new object[] { selectedOnly };
                compactPayload["havenBagChestProgress"] = havenBagChestProgress;
                return compactPayload;
            }

            var progressByArea = LoadProgressByArea(characterId);
            var activeSlotSubAreaIds = LoadKnownBountySlotSubAreaIdSet(characterId);
            var zones = BuildUiOverlayZones(character, subAreaId, areaId, progressByArea, activeSlotSubAreaIds).ToArray();
            var selected = zones.FirstOrDefault(zone =>
                Convert.ToInt32(zone["areaId"]) == areaId || Convert.ToInt32(zone["subAreaId"]) == subAreaId)
                ?? zones.FirstOrDefault()
                ?? BuildUiOverlayZonePayload(character, subAreaId, areaId, true, false, progressByArea);

            var payload = new Dictionary<string, object>(selected);
            payload["zones"] = zones.Length > 0 ? zones : new[] { selected };
            payload["havenBagChestProgress"] = havenBagChestProgress;

            return payload;
        }

        internal static Dictionary<string, object> BuildHavenBagChestProgressPayload(int completedBounties)
        {
            var safeCompletedBounties = Math.Max(0, completedBounties);
            var targets = new[] { 0, 20, 60, 150, 300 };
            var nextTarget = targets.FirstOrDefault(target => target > safeCompletedBounties);
            var isMax = nextTarget == 0;
            if (isMax)
                nextTarget = targets[targets.Length - 1];

            var currentPods = HavenBagChest.GetMaxWeight(safeCompletedBounties);
            var nextPods = HavenBagChest.GetMaxWeight(nextTarget);
            var milestones = targets
                .Select(target => (object)new Dictionary<string, object>
                {
                    { "target", target },
                    { "pods", HavenBagChest.GetMaxWeight(target) },
                    { "unlocked", safeCompletedBounties >= target }
                })
                .ToArray();

            return new Dictionary<string, object>
            {
                { "completedBounties", safeCompletedBounties },
                { "currentPods", currentPods },
                { "nextTarget", nextTarget },
                { "nextPods", nextPods },
                { "remainingBounties", isMax ? 0 : nextTarget - safeCompletedBounties },
                { "isMax", isMax },
                { "milestones", milestones }
            };
        }

        private static IEnumerable<Dictionary<string, object>> BuildUiOverlayZones(
            Character character,
            int currentSubAreaId,
            int currentAreaId,
            Dictionary<int, BountyReputationProgress> progressByArea,
            HashSet<int> activeSlotSubAreaIds)
        {
            var zoneSubAreaIds = new HashSet<int>();
            if (currentSubAreaId > 0)
                zoneSubAreaIds.Add(currentSubAreaId);

            foreach (var subAreaId in BountySlotManager.Instance.GetAvailableBountyZoneSubAreaIds())
                zoneSubAreaIds.Add(subAreaId);

            foreach (var areaId in progressByArea.Keys)
            {
                var representativeSubAreaId = areaId == currentAreaId
                    ? currentSubAreaId
                    : ResolveRepresentativeSubAreaId(areaId);
                if (representativeSubAreaId > 0)
                    zoneSubAreaIds.Add(representativeSubAreaId);
            }

            foreach (var subAreaId in activeSlotSubAreaIds)
                zoneSubAreaIds.Add(subAreaId);

            if (zoneSubAreaIds.Count == 0)
                yield return BuildUiOverlayZonePayload(character, currentSubAreaId, currentAreaId, true, true, progressByArea);
            else
            {
                foreach (var subAreaId in zoneSubAreaIds
                    .Where(id => id > 0)
                    .Distinct()
                    .GroupBy(ResolveAreaId)
                    .Where(group => group.Key > 0)
                    .Select(group =>
                    {
                        var selectedSubAreaId = group.FirstOrDefault(id => id == currentSubAreaId);
                        if (selectedSubAreaId <= 0 && group.Key == currentAreaId)
                            selectedSubAreaId = group.FirstOrDefault();
                        if (selectedSubAreaId <= 0)
                            selectedSubAreaId = group.OrderBy(id => id).First();
                        return selectedSubAreaId;
                    })
                    .OrderByDescending(id => id == currentSubAreaId || ResolveAreaId(id) == currentAreaId)
                    .ThenBy(id => FormatZoneName(ResolveAreaId(id), id)))
                {
                    var areaId = ResolveAreaId(subAreaId);
                    if (areaId <= 0)
                        continue;

                    var isCurrentZone = subAreaId == currentSubAreaId || areaId == currentAreaId;
                    yield return BuildUiOverlayZonePayload(character, subAreaId, areaId, isCurrentZone,
                        isCurrentZone || activeSlotSubAreaIds.Contains(subAreaId),
                        progressByArea);
                }
            }
        }

        private static Dictionary<string, object> BuildUiOverlayZonePayload(
            Character character,
            int subAreaId,
            int areaId,
            bool isCurrentZone,
            bool includeContracts = false,
            Dictionary<int, BountyReputationProgress> progressByArea = null)
        {
            BountyReputationProgress progress;
            if (areaId <= 0)
                progress = GetProgress(character, subAreaId);
            else if (progressByArea == null || !progressByArea.TryGetValue(areaId, out progress))
                progress = new BountyReputationProgress(character?.Id ?? 0, areaId, 0, 0, InitialFreeRefreshCredits);

            var slotRecords = includeContracts && character != null && character.Client != null && character.Client.Connected && subAreaId > 0
                ? BountySlotManager.Instance.GetPersistedSlotsForZone(character, subAreaId)
                .Where(slot => slot.Status == BountySlotStatus.Available || slot.Status == BountySlotStatus.Active)
                .OrderBy(slot => slot.Slot)
                .Take(8)
                .ToArray()
                : new BountySlotRecord[0];

            var slots = slotRecords
                .Select(slot =>
                {
                    return (object)new Dictionary<string, object>
                    {
                        { "id", slot.Id },
                        { "slot", slot.Slot },
                        { "displayName", string.IsNullOrWhiteSpace(slot.DisplayName) ? "Contrat de chasse" : NormalizeContractLabel(slot.DisplayName) },
                        { "rarity", FormatRarityLabel(slot.Rarity) },
                        { "kind", FormatContractKindLabel(slot.ContractKind) },
                        { "status", FormatStatusLabel(slot.Status) },
                        { "objectiveType", FormatObjectiveTypeLabel(slot.ObjectiveTypeEnum) },
                        { "current", slot.CurrentCount },
                        { "target", slot.TargetCount }
                    };
                })
                .ToArray();

            var contractLines = slotRecords
                .Select(FormatContractLine)
                .Cast<object>()
                .ToArray();
            var milestoneProgress = isCurrentZone && character != null
                ? BountyCycleService.BuildOverlayPayload(BountyCycleService.GetStates(character.Id, areaId))
                : BountyCycleService.BuildOverlayPayload(null);

            return new Dictionary<string, object>
            {
                { "subAreaId", subAreaId },
                { "areaId", areaId },
                { "zoneName", FormatZoneName(areaId, subAreaId) },
                { "isCurrentZone", isCurrentZone },
                { "rank", progress.Rank },
                { "maxRank", MaxRank },
                { "reputationXp", progress.ReputationXp },
                { "currentRankXp", progress.CurrentRankXp },
                { "nextRankXp", progress.NextRankXp },
                { "isMaxRank", progress.IsMaxRank },
                { "freeRefreshCredits", progress.FreeRefreshCredits },
                { "rewardBonusPercent", GetRewardBonusPercent(progress.Rank) },
                { "activeBonuses", GetActiveBonusLabels(progress.Rank).Cast<object>().ToArray() },
                { "nextUnlocks", GetNextUnlockLabels(progress.Rank).Take(4).Cast<object>().ToArray() },
                { "activeBonusCards", BuildActiveBonusCards(progress.Rank) },
                { "nextUnlockCards", BuildNextUnlockCards(progress.Rank).Take(4).Cast<object>().ToArray() },
                { "rewardCategories", BuildRewardCategoryPayloads(progress.Rank) },
                { "milestoneProgress", milestoneProgress },
                { "contractLines", contractLines },
                { "bounties", slots }
            };
        }

        public static object[] BuildRewardCategoryPayloads(int rank)
        {
            return new object[]
            {
                BuildRewardCategoryPayload("hunting", "Chasse", "Chasse", "⚔", 12628275, "Monstres et donjons", GetHuntingRewardCards()),
                BuildRewardCategoryPayload("crafting", "Atelier", "Atelier", "◆", 11048745, "Commandes de craft", GetCraftingRewardCards()),
                BuildRewardCategoryPayload("mixed", "Mandats variés", "Mandats variés", "★", 16769095, "Le choix aléatoire", GetMixedRewardCards())
            };
        }

        private static Dictionary<string, object> BuildRewardCategoryPayload(string id, string label, string shortLabel, string icon, int color, string summary, IEnumerable<Dictionary<string, object>> cards)
        {
            var cardArray = (cards ?? Enumerable.Empty<Dictionary<string, object>>()).Cast<object>().ToArray();
            return new Dictionary<string, object>
            {
                { "id", id },
                { "label", label },
                { "shortLabel", shortLabel },
                { "icon", icon },
                { "color", color },
                { "summary", summary },
                { "cards", cardArray },
                { "lines", cardArray.Select(card =>
                {
                    var dict = card as Dictionary<string, object>;
                    if (dict == null)
                        return string.Empty;

                    var title = dict.ContainsKey("title") ? Convert.ToString(dict["title"]) : string.Empty;
                    var body = dict.ContainsKey("body") ? Convert.ToString(dict["body"]) : string.Empty;
                    return string.IsNullOrWhiteSpace(body) ? title : title + " - " + body;
                }).Where(line => !string.IsNullOrWhiteSpace(line)).Cast<object>().ToArray() }
            };
        }

        private static string FormatContractLine(BountySlotRecord slot)
        {
            if (slot == null)
                return string.Empty;

            var displayName = string.IsNullOrWhiteSpace(slot.DisplayName)
                ? "Contrat de chasse"
                : StripRarityPrefix(NormalizeContractLabel(slot.DisplayName));
            var status = FormatStatusLabel(slot.Status);
            var line = FormatRarityLabel(slot.Rarity) + " - " + displayName;
            if (!string.Equals(status, "Disponible", StringComparison.Ordinal))
                line += " (" + status + ")";

            return line;
        }

        private static IEnumerable<int> LoadKnownReputationAreaIds(int characterId)
        {
            if (characterId <= 0)
                yield break;

            List<int> areaIds;
            try
            {
                areaIds = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT AreaId FROM bounty_zone_reputations WHERE CharacterId = @0", characterId)
                    .ToList());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Failed to load known reputation areas for CharacterId={0}", characterId);
                yield break;
            }

            foreach (var areaId in areaIds.Where(id => id > 0))
                yield return areaId;
        }

        private static IEnumerable<int> LoadKnownBountySlotSubAreaIds(int characterId)
        {
            if (characterId <= 0)
                yield break;

            List<int> subAreaIds;
            try
            {
                subAreaIds = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT DISTINCT SubAreaId FROM bounty_slots WHERE CharacterId = @0 AND Status IN ('AVAILABLE','ACTIVE')", characterId)
                    .ToList());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Failed to load known bounty slot areas for CharacterId={0}", characterId);
                yield break;
            }

            foreach (var subAreaId in subAreaIds.Where(id => id > 0))
                yield return subAreaId;
        }

        private static HashSet<int> LoadKnownBountySlotSubAreaIdSet(int characterId)
        {
            return new HashSet<int>(LoadKnownBountySlotSubAreaIds(characterId));
        }

        private static Dictionary<int, BountyReputationProgress> LoadProgressByArea(int characterId)
        {
            var result = new Dictionary<int, BountyReputationProgress>();
            if (characterId <= 0)
                return result;

            List<BountyZoneReputationRecord> records;
            try
            {
                records = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<BountyZoneReputationRecord>(
                        "SELECT * FROM bounty_zone_reputations WHERE CharacterId = @0",
                        characterId)
                    .ToList());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Failed to load reputation progress map for CharacterId={0}", characterId);
                return result;
            }

            foreach (var record in records.Where(record => record != null && record.AreaId > 0))
            {
                result[record.AreaId] = new BountyReputationProgress(
                    characterId,
                    record.AreaId,
                    record.ReputationXp,
                    record.ContractsCompleted,
                    record.FreeRefreshCredits,
                    record.LastRewardedRank);
            }

            return result;
        }

        private static bool HasExistingBountySlots(int characterId, int subAreaId)
        {
            if (characterId <= 0 || subAreaId <= 0)
                return false;

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT COUNT(*) FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND Status IN ('AVAILABLE','ACTIVE')",
                        characterId,
                        subAreaId)
                    .FirstOrDefault()) > 0;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Failed to check existing bounty slots for CharacterId={0}, SubAreaId={1}", characterId, subAreaId);
                return false;
            }
        }

        private static int ResolveRepresentativeSubAreaId(int areaId)
        {
            var area = World.Instance.GetArea(areaId);
            return area?.SubAreas
                .OrderBy(subArea => subArea.Id)
                .Select(subArea => subArea.Id)
                .FirstOrDefault() ?? 0;
        }

        private static string FormatZoneName(int areaId, int subAreaId)
        {
            var area = World.Instance.GetArea(areaId);
            var subArea = World.Instance.GetSubArea(subAreaId);
            var areaName = IsMissingZoneName(area?.Name) ? null : area.Name;
            var subAreaName = IsMissingZoneName(subArea?.Record?.Name) ? null : subArea.Record.Name;

            if (!string.IsNullOrWhiteSpace(areaName) && !string.IsNullOrWhiteSpace(subAreaName))
                return areaName + " - " + subAreaName;

            if (!string.IsNullOrWhiteSpace(areaName))
                return areaName;

            if (!string.IsNullOrWhiteSpace(subAreaName))
                return subAreaName;

            return areaId > 0 ? "Zone " + areaId : "Zone " + subAreaId;
        }

        private static bool IsMissingZoneName(string name)
        {
            return string.IsNullOrWhiteSpace(name)
                || string.Equals(name, "(not found)", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "not found", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetAreaName(int areaId)
        {
            return World.Instance.GetArea(areaId)?.Name ?? "Zone " + areaId;
        }

        private static string NormalizeContractLabel(string value)
        {
            return (value ?? string.Empty)
                .Replace("[Common]", "[Commun]")
                .Replace("[COMMON]", "[Commun]")
                .Replace("[Rare]", "[Rare]")
                .Replace("[RARE]", "[Rare]")
                .Replace("[Epique]", "[Épique]")
                .Replace("[Epic]", "[Épique]")
                .Replace("[EPIC]", "[Épique]")
                .Replace("[Legendaire]", "[Légendaire]")
                .Replace("[Legendary]", "[Légendaire]")
                .Replace("[LEGENDARY]", "[Légendaire]")
                .Replace("Requisition de ressources", "Réquisition de ressources")
                .Replace("bounty", "chasse")
                .Replace("Bounty", "Chasse");
        }

        private static string StripRarityPrefix(string value)
        {
            return (value ?? string.Empty)
                .Replace("[Commun] ", string.Empty)
                .Replace("[Rare] ", string.Empty)
                .Replace("[Épique] ", string.Empty)
                .Replace("[Légendaire] ", string.Empty)
                .Trim();
        }

        private static string FormatRarityLabel(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Rare: return "Rare";
                case BountyRarity.Epic: return "Épique";
                case BountyRarity.Legendary: return "Légendaire";
                default: return "Commun";
            }
        }

        private static string FormatContractKindLabel(BountyContractKind kind)
        {
            return "Standard";
        }

        private static string FormatStatusLabel(BountySlotStatus status)
        {
            switch (status)
            {
                case BountySlotStatus.Active: return "En cours";
                case BountySlotStatus.Completed: return "Termine";
                case BountySlotStatus.Expired: return "Expire";
                default: return "Disponible";
            }
        }

        private static string FormatObjectiveTypeLabel(BountyObjectiveType objectiveType)
        {
            switch (objectiveType)
            {
                case BountyObjectiveType.HarvestItems: return "Recolte";
                case BountyObjectiveType.CraftItems: return "Artisanat";
                case BountyObjectiveType.DefeatDungeon: return "Donjon";
                case BountyObjectiveType.PvpHunt: return "Guerre";
                case BountyObjectiveType.PvpKolizeum1v1: return "Kolizeum 1v1";
                case BountyObjectiveType.PvpKolizeum3v3: return "Kolizeum 3v3";
                default: return "Monstres";
            }
        }

        private static IEnumerable<string> GetUnlocksUpToRank(int rank)
        {
            if (rank >= 1) yield return "coffres de réputation";
            if (rank >= 9) yield return "bonus de gains de prime +10%";
            else if (rank >= 3) yield return "bonus de gains de prime +5%";
            if (rank >= 5) yield return "contrat rare garanti";
            if (rank >= 5) yield return "+1 contrat actif";
            if (rank >= 6) yield return "un contrat de plus au tableau";
            if (rank >= 7) yield return "contrat épique périodique";
            if (rank >= 10) yield return "contrat légendaire périodique";
        }

        private static IEnumerable<string> GetActiveBonusLabels(int rank)
        {
            foreach (var unlock in GetUnlocksUpToRank(rank))
                yield return unlock;
        }

        private static IEnumerable<string> GetNextUnlockLabels(int rank)
        {
            var nextRank = Math.Max(1, rank + 1);
            foreach (var card in BuildNextUnlockCards(rank))
            {
                var title = Convert.ToString(card["title"]);
                var body = Convert.ToString(card["body"]);
                yield return title + " : " + body;
            }
        }

        private static object[] BuildActiveBonusCards(int rank)
        {
            var cards = new List<Dictionary<string, object>>();

            if (rank >= 1)
                cards.Add(BuildCard("■", "Coffres de zone", "Chaque rang donne des coffres liés à cette zone.", 12628275));
            if (rank >= 3)
                cards.Add(BuildCard("✚", "Gains augmentés", rank >= 9 ? "Primes : +10% XP et kamas." : "Primes : +5% XP et kamas.", 6268977));
            if (rank >= 5)
            {
                cards.Add(BuildCard("◆", "Contrat rare", "Au moins un contrat rare au tableau.", 4485461));
                cards.Add(BuildCard("+", "Contrat actif",
                    "+1 contrat actif (max " + BountySlotManager.GetGlobalActiveContractLimit(BountySlotManager.GLOBAL_ACTIVE_BONUS_RANK) +
                    ") pour les primes de cette zone.", 11048745));
            }
            if (rank >= 6)
                cards.Add(BuildCard("+", "Tableau élargi", "Un contrat en plus à choisir.", 11048745));
            if (rank >= 7)
                cards.Add(BuildCard("◆", "Contrat épique", "Une offre épique revient périodiquement.", 10494192));
            if (rank >= 10)
                cards.Add(BuildCard("★", "Contrat légendaire", "Une offre légendaire revient périodiquement.", 16769095));

            if (cards.Count == 0)
                cards.Add(BuildCard("…", "Aucun bonus actif", "Termine des contrats ici pour en débloquer.", 7763574));

            return cards.Cast<object>().ToArray();
        }

        private static IEnumerable<Dictionary<string, object>> BuildNextUnlockCards(int rank)
        {
            var nextRank = Math.Max(1, rank + 1);

            if (nextRank <= 1) yield return BuildCard("■", "Rang 1", "Coffre modeste.", 12628275);
            if (nextRank <= 2) yield return BuildCard("+", "Rang 2", "Actualisation gratuite.", 11048745);
            if (nextRank <= 3) yield return BuildCard("✚", "Rang 3", "Deux coffres et +5% gains.", 6268977);
            if (nextRank <= 4) yield return BuildCard("■", "Rang 4", "Coffre radieux.", 12628275);
            if (nextRank <= 5) yield return BuildCard("◆", "Rang 5", "Contrat rare garanti et +1 contrat actif.", 4485461);
            if (nextRank <= 6) yield return BuildCard("+", "Rang 6", "Contrat en plus.", 11048745);
            if (nextRank <= 7) yield return BuildCard("◆", "Rang 7", "Coffres et offre épique.", 10494192);
            if (nextRank <= 8) yield return BuildCard("■", "Rang 8", "Coffre légendaire.", 16769095);
            if (nextRank <= 9) yield return BuildCard("✚", "Rang 9", "Bonus de gains à +10%.", 6268977);
            if (nextRank <= 10) yield return BuildCard("★", "Rang 10", "Offre légendaire.", 16769095);
        }

        private static IEnumerable<Dictionary<string, object>> GetHuntingRewardCards()
        {
            yield return BuildCard("⚔", "Activité", "Monstres et donjons.", 12628275);
            yield return BuildCard("✚", "Gains", "XP, kamas et coffre.", 6268977);
            yield return BuildCard("★", "Réputation", "Progression normale de zone.", 11048745);
            yield return BuildCard("+", "Donjons", "Plus de réputation.", 16769095);
        }

        private static IEnumerable<Dictionary<string, object>> GetCraftingRewardCards()
        {
            yield return BuildCard("◆", "Activité", "Objets à fabriquer.", 12628275);
            yield return BuildCard("✚", "Gains", "Réputation de zone ×2, XP et kamas normaux, coffre rare minimum.", 6268977);
            yield return BuildCard("★", "Métier", "XP métier si la recette le permet.", 11048745);
            yield return BuildCard("=", "Accès", "Métier requis au niveau de la recette.", 7763574);
        }

        private static IEnumerable<Dictionary<string, object>> GetMixedRewardCards()
        {
            yield return BuildCard("?", "Activité", "Tout peut tomber.", 12628275);
            yield return BuildCard("+", "Bonus principal", "+10% réputation de zone.", 16769095);
            yield return BuildCard("=", "Limite", "Pas de bonus XP, kamas ou coffre.", 7763574);
            yield return BuildCard("★", "Contrats récents", "Bonus sur les nouveaux mandats variés.", 10494192);
        }

        private static Dictionary<string, object> BuildCard(string icon, string title, string body, int color)
        {
            return new Dictionary<string, object>
            {
                { "icon", icon },
                { "title", title },
                { "body", body },
                { "color", color }
            };
        }

        public static BountyRarity GetRankRewardTreasureRarity(int rank)
        {
            if (rank <= 0)
                return BountyRarity.Common;
            if (rank <= 3)
                return BountyRarity.Rare;
            if (rank <= 7)
                return BountyRarity.Epic;

            return BountyRarity.Legendary;
        }

        public static int GetRankRewardTreasureQuantity(int rank)
        {
            switch (Math.Max(1, Math.Min(MaxRank, rank)))
            {
                case 1:
                    return 1;
                case 2:
                    return 1;
                case 3:
                    return 2;
                case 4:
                    return 1;
                case 5:
                    return 1;
                case 6:
                    return 1;
                case 7:
                    return 2;
                case 8:
                    return 1;
                case 9:
                    return 1;
                case 10:
                    return 2;
                default:
                    return 1;
            }
        }

        public static BountyRarity GetMinimumRarityForSlot(BountyReputationProgress progress, int slotIndex)
        {
            if (progress == null || slotIndex != 0)
                return BountyRarity.Common;

            if (progress.Rank >= 10 && IsMilestoneBoard(progress))
                return BountyRarity.Legendary;
            if (progress.Rank >= 8 && IsMilestoneBoard(progress))
                return BountyRarity.Epic;
            if (progress.Rank >= 5)
                return BountyRarity.Rare;

            return BountyRarity.Common;
        }

        public static BountyContractKind GetContractKindForSlot(BountyReputationProgress progress, int slotIndex, BountyRarity rarity)
        {
            return BountyContractKind.Standard;
        }

        public static int GetContractKindReputationXpBonusPercent(BountyContractKind kind)
        {
            return 0;
        }

        public static int ApplyContractKindXpBonus(int baseXp, BountyContractKind kind)
        {
            if (baseXp <= 0)
                return 0;

            var percent = GetContractKindReputationXpBonusPercent(kind);
            return baseXp + (baseXp * percent / 100);
        }

        public static string GetContractKindPrefix(BountyContractKind kind)
        {
            return string.Empty;
        }

        public static string DecorateContractDisplayName(string displayName, BountyContractKind kind)
        {
            var prefix = GetContractKindPrefix(kind);
            if (string.IsNullOrEmpty(prefix) || string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith(prefix, StringComparison.Ordinal))
                return displayName;

            return prefix + displayName;
        }

        public static void ApplyBoardRarityGuarantees(BountyRarity[] rarities, BountyReputationProgress progress)
        {
            if (rarities == null || rarities.Length == 0 || progress == null)
                return;

            var rank = progress.Rank;
            if (rank >= 10 && IsMilestoneBoard(progress))
            {
                rarities[0] = BountyRarity.Legendary;
                return;
            }

            if (rank >= 8 && IsMilestoneBoard(progress))
            {
                rarities[0] = BountyRarity.Epic;
                return;
            }

            if (rank >= 7 && progress.ContractsCompleted % 4 == 3 && !rarities.Any(r => r >= BountyRarity.Epic))
                rarities[0] = BountyRarity.Epic;
            else if (rank >= 5 && !rarities.Any(r => r >= BountyRarity.Rare))
                rarities[0] = BountyRarity.Rare;
        }

        private static bool IsMilestoneBoard(BountyReputationProgress progress)
        {
            return progress != null && ((progress.ContractsCompleted + 1) % EliteContractInterval) == 0;
        }

        public static int ResolveAreaId(int subAreaId)
        {
            if (subAreaId <= 0)
                return 0;

            var subArea = World.Instance.GetSubArea(subAreaId);
            if (subArea?.Area != null)
                return subArea.Area.Id;

            try
            {
                return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                    .Query<int>("SELECT AreaId FROM world_subareas WHERE Id = @0", subAreaId)
                    .FirstOrDefault());
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Failed to resolve AreaId for SubAreaId={0}", subAreaId);
                return 0;
            }
        }

        private static void GrantPendingRankRewards(Character character, BountyZoneReputationRecord record, int oldRank, int newRank)
        {
            if (character == null || record == null)
                return;

            var fromRank = Math.Max(oldRank + 1, record.LastRewardedRank + 1);
            var toRank = Math.Min(MaxRank, newRank);
            if (fromRank > toRank)
                return;

            for (var rank = fromRank; rank <= toRank; rank++)
            {
                var result = GrantRankReward(character, record, rank);
                record.LastRewardedRank = Math.Max(record.LastRewardedRank, rank);
                SaveRecord(record);

                character.SendServerMessage(FormatRankUpMessage(rank, result), Color.LightGreen);
            }
        }

        private static BountyRankRewardResult GrantRankReward(Character character, BountyZoneReputationRecord record, int rank)
        {
            var result = new BountyRankRewardResult(rank);
            GiveRankTreasure(character, record.AreaId, rank, result);

            switch (rank)
            {
                case 2:
                    AddFreeRefresh(record, result, 1);
                    break;
                case 3:
                    result.Unlocks.Add("bonus récompenses de chasse de zone +5%");
                    break;
                case 5:
                    result.Unlocks.Add("garantie rare au tableau");
                    break;
                case 6:
                    AddFreeRefresh(record, result, 1);
                    result.Unlocks.Add("+1 contrat propose au tableau");
                    break;
                case 7:
                    result.Unlocks.Add("garantie épique périodique");
                    break;
                case 9:
                    result.Unlocks.Add("bonus récompenses de chasse de zone total +10%");
                    break;
                case 10:
                    TryGrantZoneTitle(character, record.AreaId, result);
                    result.Unlocks.Add("garantie légendaire périodique");
                    break;
            }

            return result;
        }

        private static void GiveRankTreasure(Character character, int areaId, int rank, BountyRankRewardResult result)
        {
            var rarity = GetRankRewardTreasureRarity(rank);
            var quantity = GetRankRewardTreasureQuantity(rank);
            GiveTreasure(character, areaId, rarity, quantity, result);
            result.Unlocks.Add("coffre de reputation de zone rang " + rank);
        }

        private static void AddFreeRefresh(BountyZoneReputationRecord record, BountyRankRewardResult result, int amount)
        {
            var before = record.FreeRefreshCredits;
            record.FreeRefreshCredits = Math.Min(MaxFreeRefreshCredits, record.FreeRefreshCredits + Math.Max(0, amount));
            var gained = record.FreeRefreshCredits - before;
            if (gained > 0)
                result.ImmediateRewards.Add("+" + gained + " refresh gratuit");
            else
                result.ImmediateRewards.Add("refresh gratuit deja au plafond");
        }

        private static void GiveTreasure(Character character, int areaId, BountyRarity rarity, int quantity, BountyRankRewardResult result)
        {
            var itemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity);
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            if (template == null)
            {
                result.Fallbacks.Add("coffre " + rarity + " introuvable (#" + itemId + ")");
                return;
            }

            var effects = BountyTreasureMetadata.RepeatUnitEffects(BountyTreasureMetadata.BuildAreaEffects(areaId), quantity);
            var item = effects.Count > 0
                ? character.Inventory.AddItem(template, effects, quantity)
                : character.Inventory.AddItem(template, quantity);

            if (item == null)
            {
                result.Fallbacks.Add("coffre " + template.Name + " non attribué");
                return;
            }

            if (character.Client != null)
            {
                character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 21, quantity, template.Id);
            }

            result.ImmediateRewards.Add(quantity + "x " + template.Name);
        }

        private static void TryGrantZoneTitle(Character character, int areaId, BountyRankRewardResult result)
        {
            try
            {
                var titleId = ResolveZoneTitleId(areaId);
                if (!titleId.HasValue)
                {
                    result.Fallbacks.Add("aucun titre mappe pour cette zone");
                    return;
                }

                if (!TinselManager.Instance.Titles.ContainsKey(titleId.Value))
                {
                    result.Fallbacks.Add("titre zone #" + titleId.Value + " absent de la DB");
                    return;
                }

                if (character.HasTitle(titleId.Value))
                {
                    result.Unlocks.Add("titre de zone deja acquis (#" + titleId.Value + ")");
                    return;
                }

                character.AddTitle(titleId.Value);
                result.ImmediateRewards.Add("titre de zone #" + titleId.Value);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Could not grant zone title for AreaId={0}", areaId);
                result.Fallbacks.Add("titre de zone indisponible");
            }
        }

        private static short? ResolveZoneTitleId(int areaId)
        {
            // Conservative mapping only: these are existing visible title IDs in standard data.
            // Unknown/custom zones fallback cleanly with no crash or unsafe D2O dependency.
            switch (areaId)
            {
                case 0: return 20;
                case 7: return 27;
                case 11: return 39;
                case 18: return 40;
                case 28: return 41;
                default: return null;
            }
        }

        private static string FormatRankUpMessage(int rank, BountyRankRewardResult result)
        {
            var rewards = result.ImmediateRewards.Count > 0 ? string.Join(", ", result.ImmediateRewards) : "aucune recompense immediate";
            var unlocks = result.Unlocks.Count > 0 ? string.Join(", ", result.Unlocks) : "aucun nouveau bonus";
            var fallback = result.Fallbacks.Count > 0 ? " | Fallback: " + string.Join(", ", result.Fallbacks) : string.Empty;
            return string.Format("Reputation de chasse de zone : rang {0} atteint ! Recompense: {1}. Bonus/deblocages: {2}.{3}",
                rank, rewards, unlocks, fallback);
        }

        private static int GetBaseXp(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Rare: return 50;
                case BountyRarity.Epic: return 85;
                case BountyRarity.Legendary: return 140;
                default: return 30;
            }
        }

        private static double GetZoneReputationMultiplier(int zoneLevel)
        {
            return 1.0d + Math.Max(0, zoneLevel - 1) * 0.01d;
        }

        private static int ResolveZoneLevel(BountySlotRecord contract)
        {
            try
            {
                return BountyLootManager.Instance.GetAreaLevel(0, contract.EffectiveSubAreaId);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Could not resolve zone level for SubArea {0}", contract.EffectiveSubAreaId);
                return 1;
            }
        }

        private static BountyZoneReputationRecord LoadRecord(int characterId, int areaId)
        {
            return ExecuteDb(() => WorldServer.Instance.DBAccessor.Database
                .Query<BountyZoneReputationRecord>(
                    "SELECT * FROM bounty_zone_reputations WHERE CharacterId = @0 AND AreaId = @1 LIMIT 1",
                    characterId,
                    areaId)
                .FirstOrDefault());
        }

        private static BountyZoneReputationRecord LoadOrCreateRecord(int characterId, int areaId)
        {
            return LoadRecord(characterId, areaId) ?? new BountyZoneReputationRecord
            {
                CharacterId = characterId,
                AreaId = areaId,
                ReputationXp = 0,
                ContractsCompleted = 0,
                FreeRefreshCredits = InitialFreeRefreshCredits,
                InitialFreeRefreshGranted = 1,
                LastRewardedRank = 0,
                UpdatedAt = DateTime.UtcNow
            };
        }

        private static void SaveRecord(BountyZoneReputationRecord record)
        {
            if (record == null)
                return;

            record.UpdatedAt = DateTime.UtcNow;
            record.FreeRefreshCredits = Math.Max(0, Math.Min(MaxFreeRefreshCredits, record.FreeRefreshCredits));
            record.InitialFreeRefreshGranted = record.InitialFreeRefreshGranted != 0 ? 1 : 0;

            if (record.Id > 0)
            {
                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Update(record));
                return;
            }

            try
            {
                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Insert(record));
            }
            catch
            {
                var existing = LoadRecord(record.CharacterId, record.AreaId);
                if (existing == null)
                    throw;

                existing.ReputationXp = record.ReputationXp;
                existing.ContractsCompleted = record.ContractsCompleted;
                existing.FreeRefreshCredits = record.FreeRefreshCredits;
                existing.InitialFreeRefreshGranted = record.InitialFreeRefreshGranted;
                existing.LastRewardedRank = record.LastRewardedRank;
                existing.UpdatedAt = record.UpdatedAt;
                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Update(existing));
            }
        }

        private static void GrantMissingInitialFreeRefreshCredits()
        {
            try
            {
                ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(@"
UPDATE bounty_zone_reputations
SET FreeRefreshCredits = LEAST(@0, GREATEST(FreeRefreshCredits, 0) + @1),
    InitialFreeRefreshGranted = 1
WHERE InitialFreeRefreshGranted = 0",
                    MaxFreeRefreshCredits,
                    InitialFreeRefreshCredits));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Could not grant missing initial free refresh credits");
            }
        }

        private static void EnsureColumn(string columnName, string definition)
        {
            try
            {
                var count = ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Query<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'bounty_zone_reputations'
  AND COLUMN_NAME = @0", columnName).FirstOrDefault());

                if (count == 0)
                    ExecuteDb(() => WorldServer.Instance.DBAccessor.Database.Execute(
                        "ALTER TABLE bounty_zone_reputations ADD COLUMN " + columnName + " " + definition));
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyReputationService] Could not ensure column {0}", columnName);
            }
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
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

        private static void ExecuteDb(Action action)
        {
            ExecuteDb(() =>
            {
                action();
                return true;
            });
        }
    }

    public sealed class BountyRankRewardResult
    {
        public BountyRankRewardResult(int rank)
        {
            Rank = rank;
            ImmediateRewards = new List<string>();
            Unlocks = new List<string>();
            Fallbacks = new List<string>();
        }

        public int Rank { get; }
        public List<string> ImmediateRewards { get; }
        public List<string> Unlocks { get; }
        public List<string> Fallbacks { get; }
    }

    public struct BountyRarityWeights
    {
        public BountyRarityWeights(int common, int rare, int epic, int legendary)
        {
            Common = common;
            Rare = rare;
            Epic = epic;
            Legendary = legendary;
        }

        public int Common { get; }
        public int Rare { get; }
        public int Epic { get; }
        public int Legendary { get; }
        public int Total => Common + Rare + Epic + Legendary;

        public override string ToString()
        {
            return string.Format("{0}/{1}/{2}/{3}", Common, Rare, Epic, Legendary);
        }
    }
}

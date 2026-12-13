using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public sealed class BountyAmbushCommand : InGameSubCommand
    {
        public BountyAmbushCommand()
        {
            Aliases = new[] { "ambush" };
            RequiredRole = RoleEnum.Administrator;
            ParentCommandType = typeof(BountyCommand);
            Description = "Inspect the defensive hunt or schedule its normal warning sequence (probe).";
            AddParameter<string>("action", "a", "status or probe", "status");
        }

        public override void Execute(GameTrigger trigger)
        {
            var service = trigger.Character.BountyAmbush;
            if (service == null) { trigger.ReplyError("Defensive hunt unavailable."); return; }
            if (trigger.Get<string>("action") == "probe")
                trigger.Reply("Probe scheduled: " + service.RequestProbe());
            trigger.Reply(service.Describe());
        }
    }

    /// <summary>
    /// Admin commands for the bounty/contract system
    /// Usage: .bounty [subcommand]
    /// </summary>
    public class BountyCommand : SubCommandContainer
    {
        public BountyCommand()
        {
            Aliases = new[] { "bounty", "contrat", "contract" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Provides commands to manage the bounty contract system";
        }
    }

    /// <summary>
    /// List available bounties in the current zone
    /// Usage: .bounty list
    /// </summary>
    public class BountyListCommand : InGameSubCommand
    {
        public BountyListCommand()
        {
            Aliases = new[] { "list", "ls" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "List bounty contracts available in your current zone";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? $"SubArea {subAreaId}";
            var zoneId = subArea?.Area?.Id ?? subAreaId;
            var subAreaName = subArea != null ? subArea.Record.Name : $"SubArea {subAreaId}";
            var slots = BountySlotManager.Instance.GetSlotsForZone(character, subAreaId);

            if (slots.Count == 0)
            {
                trigger.Reply("No bounty contracts available in this zone (no monsters here?).");
                return;
            }

            trigger.ReplyBold($"=== Bounty Contracts in {zoneName} (area {zoneId}) ===");
            trigger.Reply($"Current sub-zone: {subAreaName} ({subAreaId})");

            foreach (var slot in slots.OrderBy(s => s.Slot))
            {
                Color statusColor;
                switch (slot.Status)
                {
                    case BountySlotStatus.Available: statusColor = Color.Green; break;
                    case BountySlotStatus.Active: statusColor = Color.Yellow; break;
                    case BountySlotStatus.Completed: statusColor = Color.Cyan; break;
                    case BountySlotStatus.Expired: statusColor = Color.Gray; break;
                    default: statusColor = Color.White; break;
                }

                string rarityStr;
                switch (slot.Rarity)
                {
                    case BountyRarity.Legendary: rarityStr = "[LEGENDARY]"; break;
                    case BountyRarity.Epic: rarityStr = "[EPIC]"; break;
                    case BountyRarity.Rare: rarityStr = "[RARE]"; break;
                    default: rarityStr = "[COMMON]"; break;
                }

                var progress = slot.Status == BountySlotStatus.Active
                    ? $" ({slot.CurrentCount}/{slot.TargetCount})"
                    : "";

                var expiresIn = (slot.ExpiresAt - System.DateTime.UtcNow).TotalMinutes;
                var expiresStr = expiresIn > 0 ? $" (expires in {expiresIn:F0}min)" : " [EXPIRED]";

                trigger.Reply($"[{slot.Slot}] {rarityStr} {slot.DisplayName}{progress} - {slot.Status}{expiresStr}");
            }
        }
    }

    /// <summary>
    /// Accept a bounty contract
    /// Usage: .bounty accept [slot]
    /// </summary>
    public class BountyAcceptCommand : InGameSubCommand
    {
        public BountyAcceptCommand()
        {
            Aliases = new[] { "accept", "take" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Accept a bounty contract from the current zone";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<int>("slot", "slot", $"Slot number (0 to {BountySlotManager.SLOTS_PER_ZONE - 1})", 0);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var slotIndex = trigger.Get<int>("slot");
            var subAreaId = character.Map?.SubArea?.Id ?? 0;

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var slots = BountySlotManager.Instance.GetSlotsForZone(character, subAreaId);
            var targetSlot = slots.FirstOrDefault(s => s.Slot == slotIndex);

            if (targetSlot == null)
            {
                trigger.ReplyError($"Slot {slotIndex} not found. Use .bounty list to see available slots.");
                return;
            }

            if (BountyContractLifecycle.Instance.Accept(character, targetSlot.Id).Success)
            {
                trigger.Reply($"Contract accepted: {targetSlot.DisplayName}");
                trigger.Reply($"Target: Kill {targetSlot.TargetCount} monsters (ID: {targetSlot.TargetId})");
            }
            else
            {
                trigger.ReplyError("Could not accept this contract. It may be expired or already active.");
            }
        }
    }

    /// <summary>
    /// Show active bounty contracts
    /// Usage: .bounty active
    /// </summary>
    public class BountyActiveCommand : InGameSubCommand
    {
        public BountyActiveCommand()
        {
            Aliases = new[] { "active", "current" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "List your active bounty contracts";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var activeContracts = BountySlotManager.Instance.GetActiveContracts(character);

            if (activeContracts.Count == 0)
            {
                trigger.Reply("You have no active bounty contracts.");
                return;
            }

            trigger.ReplyBold("=== Your Active Contracts ===");

            foreach (var contract in activeContracts)
            {
                var progressPercent = (contract.CurrentCount * 100.0 / contract.TargetCount);
                trigger.Reply($"- {contract.DisplayName}: {contract.CurrentCount}/{contract.TargetCount} ({progressPercent:F0}%)");
            }
        }
    }

    /// <summary>
    /// Simulate a monster kill for testing
    /// Usage: .bounty simkill [monsterId]
    /// </summary>
    public class BountySimKillCommand : InGameSubCommand
    {
        public BountySimKillCommand()
        {
            Aliases = new[] { "simkill", "fakekill" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Simulate killing a monster (for testing bounty progress)";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<int>("monsterId", "mid", "Monster template ID to simulate killing");
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var monsterId = trigger.Get<int>("monsterId");

            trigger.Reply($"Simulating kill of monster ID {monsterId}...");
            BountyContractLifecycle.Instance.Progress(character,
                BountyProgressEvent.Fight(new[] { monsterId }));
            trigger.Reply("Done. Use .bounty active to check progress.");
        }
    }

    /// <summary>
    /// Refresh all bounties in current zone (admin only)
    /// Usage: .bounty refresh
    /// </summary>
    public class BountyRefreshCommand : InGameSubCommand
    {
        public BountyRefreshCommand()
        {
            Aliases = new[] { "refresh", "regen" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Force refresh of bounty contracts in current zone";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? $"SubArea {subAreaId}";
            var zoneId = subArea?.Area?.Id ?? subAreaId;

            // Invalidate and regenerate slots
            trigger.Reply($"Refreshing bounties for zone {zoneName} (area {zoneId})...");
            BountyZoneItemsResolver.Instance.ClearCaches();

            // Delete + cache invalidation + regeneration
            var newSlots = BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);

            trigger.Reply($"Generated {newSlots.Count} new bounty contracts.");
            trigger.Reply("Use .bounty list to see them.");
        }
    }

    /// <summary>
    /// Simulate contract completions and trigger a milestone for testing.
    /// Usage: .bounty testmilestone [harvest|craft|hunt]
    /// Primes the counter to 9 then triggers the 10th completion through the real flow
    /// so the milestone contract replaces a real board slot.
    /// </summary>
    public class BountyTestMilestoneCommand : InGameSubCommand
    {
        public BountyTestMilestoneCommand()
        {
            Aliases = new[] { "testmilestone", "testms" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Simulate completions and trigger a milestone (harvest/craft/hunt). Use .bounty active to see the result.";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<string>("type", "t", "Contract type: harvest, craft, or hunt", "hunt");
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var type = (trigger.Get<string>("type") ?? "hunt").ToLower();
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            if (subAreaId <= 0)
            {
                trigger.ReplyError("You must be on a valid map with a subarea.");
                return;
            }

            var areaId = BountyReputationService.ResolveAreaId(subAreaId);
            if (areaId <= 0)
            {
                trigger.ReplyError("Could not resolve area for this subarea.");
                return;
            }

            BountyObjectiveType objectiveType;
            switch (type)
            {
                case "harvest": objectiveType = BountyObjectiveType.HarvestItems; break;
                case "craft": objectiveType = BountyObjectiveType.CraftItems; break;
                default: objectiveType = BountyObjectiveType.DefeatMonsters; break;
            }

            // 1. Prime the counter with 9 completions
            var before = BountyContractCompletionService.CountByAreaAndType(
                character.Id, areaId, (int)objectiveType);
            var primeCount = 9 - (before % 10);
            if (primeCount < 0) primeCount += 10;

            trigger.Reply($"Priming {primeCount} x {objectiveType} completions (current: {before})...");

            for (var i = 0; i < primeCount; i++)
            {
                var tempSlot = new BountySlotRecord
                {
                    CharacterId = character.Id,
                    SubAreaId = subAreaId,
                    Slot = 200 + i,
                    ObjectiveType = (int)objectiveType,
                    Rarity = BountyRarity.Common,
                    Status = BountySlotStatus.Completed,
                    ExpiresAt = DateTime.UtcNow.AddHours(1),
                    CompletedAt = DateTime.UtcNow,
                    TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Common),
                    DisplayName = $"[TEST] {objectiveType} prime #{i + 1}"
                };
                tempSlot.Targets = new List<BountyTarget> { new BountyTarget(31, 1) };
                tempSlot.SyncTargetsToJson();
                BountyContractCompletionService.TryRecordCompletion(character, tempSlot);
            }

            var after = BountyContractCompletionService.CountByAreaAndType(
                character.Id, areaId, (int)objectiveType);
            trigger.Reply($"Counter primed: {before} → {after}. Triggering milestone...");

            // 2. Find a real board slot and complete it through the normal flow
            var boardSlots = BountySlotManager.Instance.GetSlotsForZone(character, subAreaId);
            var targetSlot = boardSlots.FirstOrDefault(s => s.Status == BountySlotStatus.Available || s.Status == BountySlotStatus.Active);
            if (targetSlot == null)
            {
                // Force-refresh to get fresh slots
                var newSlots = BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);
                targetSlot = newSlots.FirstOrDefault(s => s.Status == BountySlotStatus.Available || s.Status == BountySlotStatus.Active);
            }

            if (targetSlot == null)
            {
                trigger.ReplyError("No board slot available to trigger milestone. Try refreshing the board first.");
                return;
            }

            // Override the slot's type to match our test
            targetSlot.ObjectiveType = (int)objectiveType;
            targetSlot.Rarity = BountyRarity.Common;
            targetSlot.Status = BountySlotStatus.Active;
            targetSlot.AcceptedAt = DateTime.UtcNow;
            targetSlot.DisplayName = $"[TEST MILESTONE TRIGGER] {objectiveType}";
            targetSlot.TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Common);
            targetSlot.Targets = new List<BountyTarget> { new BountyTarget(31, 1) };
            targetSlot.SyncTargetsToJson();

            // Complete through the real flow → milestone triggers
            BountySlotManager.Instance.CompleteContract(character, targetSlot);

            var totalAfter = BountyContractCompletionService.CountByArea(character.Id, areaId);
            var typeAfter = BountyContractCompletionService.CountByAreaAndType(
                character.Id, areaId, (int)objectiveType);

            trigger.Reply($"Milestone triggered! Total completions: {totalAfter}, {objectiveType}: {typeAfter}. " +
                          $"Check .bounty active to see the milestone contract.");
        }
    }

    /// <summary>
    /// Preview bounty board shuffles in the current zone without using a recruiter or writing slots.
    /// Usage: .bounty shuffle [rolls]
    /// </summary>
    public class BountyShuffleCommand : InGameSubCommand
    {
        public BountyShuffleCommand()
        {
            Aliases = new[] { "shuffle", "roll", "preview" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Preview bounty shuffles for the current zone without saving them";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<int>("rolls", "n", "Number of boards to simulate (1 to 20)", 5, isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var rolls = Math.Max(1, Math.Min(20, trigger.Get<int>("rolls")));
            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? $"SubArea {subAreaId}";
            var zoneId = subArea?.Area?.Id ?? subAreaId;
            var subAreaName = subArea != null ? subArea.Record.Name : $"SubArea {subAreaId}";

            BountyZoneItemsResolver.Instance.ClearCaches();
            var boards = BountySlotManager.Instance.PreviewZoneShuffle(character, subAreaId, rolls);

            trigger.ReplyBold($"=== Bounty Shuffle Preview: {zoneName} (area {zoneId}) ===");
            trigger.Reply($"Current sub-zone: {subAreaName} ({subAreaId})");
            var reputation = BountyReputationService.GetProgress(character, subAreaId);
            trigger.Reply($"Reputation: {reputation.FormatProgress()} | free refresh {reputation.FreeRefreshCredits} | rarity weights {BountyReputationService.GetRarityWeights(reputation.Rank)}");
            trigger.Reply($"Rolls: {boards.Count} | no recruiter, no DB write");

            if (boards.Count == 0)
            {
                trigger.Reply("No bounty objectives could be generated in this zone.");
                return;
            }

            for (var boardIndex = 0; boardIndex < boards.Count; boardIndex++)
            {
                var board = boards[boardIndex];
                var summary = board
                    .GroupBy(slot => slot.ObjectiveTypeEnum)
                    .Select(group => $"{GetObjectiveLabel(group.Key)}={group.Count()}")
                    .ToList();

                trigger.ReplyBold($"-- Shuffle #{boardIndex + 1}: {string.Join(", ", summary)} --");
                foreach (var slot in board.OrderBy(slot => slot.Slot))
                {
                    trigger.Reply($"[{slot.Slot}] {GetRarityLabel(slot.Rarity)} {GetObjectiveLabel(slot.ObjectiveTypeEnum)} - {DescribeTargets(slot)}");
                }
            }
        }

        private static string GetRarityLabel(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary: return "[LEG]";
                case BountyRarity.Epic: return "[EPI]";
                case BountyRarity.Rare: return "[RAR]";
                default: return "[COM]";
            }
        }

        private static string GetObjectiveLabel(BountyObjectiveType type)
        {
            switch (type)
            {
                case BountyObjectiveType.HarvestItems: return "recolte";
                case BountyObjectiveType.CraftItems: return "craft";
                case BountyObjectiveType.DefeatDungeon: return "donjon";
                default: return "monstre";
            }
        }

        private static string DescribeTargets(BountySlotRecord slot)
        {
            var targets = slot.Targets != null && slot.Targets.Count > 0
                ? slot.Targets
                : new System.Collections.Generic.List<BountyTarget> { new BountyTarget(slot.TargetId, slot.TargetCount) };

            return string.Join(" + ", targets.Select(target =>
                $"{target.TargetCount}x {DescribeTarget(slot.ObjectiveTypeEnum, target.MonsterId)}"));
        }

        private static string DescribeTarget(BountyObjectiveType type, int targetId)
        {
            switch (type)
            {
                case BountyObjectiveType.HarvestItems:
                    return DescribeItem(targetId);

                case BountyObjectiveType.CraftItems:
                    return DescribeCraft(targetId);

                case BountyObjectiveType.DefeatDungeon:
                    return DescribeDungeon(targetId);

                default:
                    var monster = Game.Actors.RolePlay.Monsters.MonsterManager.Instance.GetTemplate(targetId);
                    return monster != null ? $"{monster.Name} ({targetId})" : $"Monster#{targetId}";
            }
        }

        private static string DescribeItem(int itemId)
        {
            var item = ItemManager.Instance.TryGetTemplate(itemId);
            return item != null ? $"{item.Name} ({itemId})" : $"Item#{itemId}";
        }

        private static string DescribeCraft(int itemId)
        {
            if (!JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) || recipe == null)
                return DescribeItem(itemId);

            var job = JobManager.Instance.GetJobTemplate(recipe.JobId);
            var jobName = job?.Name ?? $"Job {recipe.JobId}";
            return $"{DescribeItem(itemId)} lvl {(int)recipe.ResultLevel}, {jobName}";
        }

        private static string DescribeDungeon(int dungeonId)
        {
            var dungeon = BountySlotManager.Instance.GetAllDungeons().FirstOrDefault(entry => entry.Id == dungeonId);
            if (dungeon == null)
                return $"Dungeon#{dungeonId}";

            var name = Stump.Server.WorldServer.Database.I18n.TextManager.Instance.GetText(dungeon.NameId);
            return string.IsNullOrWhiteSpace(name) ? $"Dungeon#{dungeonId}" : $"{name} ({dungeonId})";
        }
    }

    /// <summary>
    /// Show or edit bounty reputation for the current zone.
    /// Usage: .bounty reputation [add|reset] [xp]
    /// </summary>
    public class BountyReputationCommand : InGameSubCommand
    {
        public BountyReputationCommand()
        {
            Aliases = new[] { "reputation", "rep", "rank" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Show or edit bounty reputation for the current zone";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<string>("action", "action", "Optional action: add or reset", string.Empty, isOptional: true);
            AddParameter<int>("xp", "xp", "XP amount for add", 0, isOptional: true);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var action = (trigger.Get<string>("action") ?? string.Empty).Trim().ToLowerInvariant();
            BountyReputationProgress progress;

            switch (action)
            {
                case "add":
                    var xp = trigger.Get<int>("xp");
                    if (xp == 0)
                    {
                        trigger.ReplyError("Usage: .bounty reputation add <xp>");
                        return;
                    }
                    progress = BountyReputationService.AddXp(character, subAreaId, xp);
                    trigger.Reply($"Added {xp} reputation XP.");
                    break;

                case "reset":
                    progress = BountyReputationService.Reset(character, subAreaId);
                    trigger.Reply("Reputation reset for this zone.");
                    break;

                case "":
                    progress = BountyReputationService.GetProgress(character, subAreaId);
                    break;

                default:
                    trigger.ReplyError("Usage: .bounty reputation [add|reset] [xp]");
                    return;
            }

            ReplyReputation(trigger, character, subAreaId, progress);
        }

        private static void ReplyReputation(GameTrigger trigger, Game.Actors.RolePlay.Characters.Character character,
            int subAreaId, BountyReputationProgress progress)
        {
            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? $"SubArea {subAreaId}";
            var weights = BountyReputationService.GetRarityWeights(progress.Rank);

            trigger.ReplyBold($"=== Bounty Reputation: {zoneName} ===");
            trigger.Reply($"Area: {progress.AreaId} | rank: {progress.Rank} | XP: {progress.ReputationXp}");
            if (!progress.IsMaxRank)
                trigger.Reply($"Next rank: {progress.ReputationXp - progress.CurrentRankXp}/{progress.NextRankXp - progress.CurrentRankXp}");
            trigger.Reply($"Contracts completed: {progress.ContractsCompleted} | elite: {progress.EliteProgress}/10");
            trigger.Reply($"Free refresh credits: {progress.FreeRefreshCredits}/{BountyReputationService.MaxFreeRefreshCredits}");
            trigger.Reply($"Rarity weights: common/rare/epic/legendary = {weights}");
        }
    }

    /// <summary>
    /// Show the craft bounty candidate pool for the current zone.
    /// Usage: .bounty craftpool
    /// </summary>
    public class BountyCraftPoolCommand : InGameSubCommand
    {
        private const int BaseJobCraftLevel = 200;

        public BountyCraftPoolCommand()
        {
            Aliases = new[] { "craftpool", "crafts", "craftdiag" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Show craft bounty candidates grouped by job in the current zone";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? "Unknown";
            var zoneId = subArea?.Area?.Id ?? subAreaId;
            var subAreaName = subArea != null ? subArea.Record.Name : "Unknown";

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var localZoneItems = BountyZoneItemsResolver.Instance.GetCraftableItems(subAreaId);
            var rawBountyItems = BountyZoneItemsResolver.Instance.GetBountyCraftableItems(subAreaId);
            var craftZoneLevel = BountySlotManager.GetBountyZoneLevelForDiagnostics(subAreaId);
            var bountyItems = BountySlotManager.FilterCraftCandidatesForZone(
                    BountySlotManager.BuildBountyCraftTargetCandidates(rawBountyItems, craftZoneLevel), craftZoneLevel)
                .Select(candidate => candidate.ItemId)
                .Distinct()
                .ToList();
            var entries = bountyItems
                .Select(itemId => BuildCraftPoolEntry(character, itemId))
                .Where(entry => entry != null)
                .ToList();
            var characterEntries = entries.Where(entry => entry.CharacterCanCraft).ToList();

            trigger.ReplyBold($"=== Bounty Craft Pool: {zoneName} (area {zoneId}) ===");
            trigger.Reply($"Current sub-zone: {subAreaName} ({subAreaId})");
            trigger.Reply($"Strict all-zone-ingredient crafts: {localZoneItems.Count}");
            trigger.Reply($"Bounty resolver crafts: {rawBountyItems.Count}");
            trigger.Reply($"Bounty zone-appropriate crafts (zone {craftZoneLevel}): {entries.Count}/{bountyItems.Count}");
            trigger.Reply($"Craftable by {character.Name}: {characterEntries.Count}");

            if (entries.Count == 0)
            {
                trigger.Reply("No valid craft bounty candidates in this zone.");
                return;
            }

            var grouped = entries
                .GroupBy(entry => entry.JobId)
                .Select(group => new
                {
                    JobName = group.First().JobName,
                    ZoneCount = group.Count(),
                    CharacterCount = group.Count(entry => entry.CharacterCanCraft),
                    MaxZoneLevel = group.Max(entry => entry.ResultLevel),
                    MaxCharacterLevel = group.Where(entry => entry.CharacterCanCraft)
                        .Select(entry => entry.ResultLevel)
                        .DefaultIfEmpty(0)
                        .Max(),
                    Examples = group.Where(entry => entry.CharacterCanCraft)
                        .OrderByDescending(entry => entry.ResultLevel)
                        .ThenBy(entry => entry.ItemName)
                        .Take(4)
                        .ToList()
                })
                .OrderByDescending(group => group.CharacterCount)
                .ThenByDescending(group => group.ZoneCount)
                .ThenBy(group => group.JobName)
                .ToList();

            foreach (var group in grouped)
            {
                var maxCharacterLevel = group.MaxCharacterLevel > 0 ? group.MaxCharacterLevel.ToString() : "-";
                trigger.Reply($"- {group.JobName}: perso {group.CharacterCount}, zone {group.ZoneCount}, max perso {maxCharacterLevel}, max zone {group.MaxZoneLevel}");

                if (group.Examples.Count > 0)
                {
                    var examples = group.Examples.Select(entry => $"{entry.ItemName} ({entry.ItemId}, lvl {entry.ResultLevel})");
                    trigger.Reply($"  -> {string.Join(", ", examples)}");
                }
            }
        }

        private static CraftPoolEntry BuildCraftPoolEntry(Game.Actors.RolePlay.Characters.Character character, int itemId)
        {
            if (!JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) || recipe == null)
                return null;

            var jobTemplate = JobManager.Instance.GetJobTemplate(recipe.JobId);
            var jobName = jobTemplate?.Name ?? $"Job {recipe.JobId}";
            var itemName = ItemManager.Instance.TryGetTemplate(itemId)?.Name ?? $"Item#{itemId}";
            var characterJobLevel = ResolveCharacterCraftJobLevel(character, recipe.JobId);

            return new CraftPoolEntry
            {
                ItemId = itemId,
                ItemName = itemName,
                JobId = recipe.JobId,
                JobName = jobName,
                ResultLevel = (int)recipe.ResultLevel,
                CharacterJobLevel = characterJobLevel,
                CharacterCanCraft = characterJobLevel >= recipe.ResultLevel
            };
        }

        private static int ResolveCharacterCraftJobLevel(Game.Actors.RolePlay.Characters.Character character, int jobId)
        {
            if (jobId == (int)JobEnum.BASE)
                return BaseJobCraftLevel;

            var job = character?.Jobs?.FirstOrDefault(entry => entry.Id == jobId);
            return job?.Level ?? 0;
        }

        private class CraftPoolEntry
        {
            public int ItemId { get; set; }
            public string ItemName { get; set; }
            public int JobId { get; set; }
            public string JobName { get; set; }
            public int ResultLevel { get; set; }
            public int CharacterJobLevel { get; set; }
            public bool CharacterCanCraft { get; set; }
        }
    }

    /// <summary>
    /// Show the gathering bounty candidate pool for the current zone.
    /// Usage: .bounty gatherpool
    /// </summary>
    public class BountyGatherPoolCommand : InGameSubCommand
    {
        public BountyGatherPoolCommand()
        {
            Aliases = new[] { "gatherpool", "gathers", "harvestpool" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Show gathering bounty candidates grouped by job in the current zone";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var subArea = character.Map?.SubArea;
            var zoneName = subArea?.Area != null ? subArea.Area.Name : subArea?.Record?.Name ?? "Unknown";
            var zoneId = subArea?.Area?.Id ?? subAreaId;
            var subAreaName = subArea != null ? subArea.Record.Name : "Unknown";

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var localTargets = BountyZoneItemsResolver.Instance.GetHarvestableTargets(subAreaId);
            var bountyTargets = BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(subAreaId);
            var entries = bountyTargets
                .Select(target => BuildGatherPoolEntry(character, target))
                .Where(entry => entry != null)
                .ToList();
            var characterEntries = entries.Where(entry => entry.CharacterCanHarvest).ToList();

            trigger.ReplyBold($"=== Bounty Gather Pool: {zoneName} (area {zoneId}) ===");
            trigger.Reply($"Current sub-zone: {subAreaName} ({subAreaId})");
            trigger.Reply($"Current sub-zone gather resources: {localTargets.Count}");
            trigger.Reply($"Bounty gather resources: {entries.Count}/{bountyTargets.Count}");
            trigger.Reply($"Harvestable by {character.Name}: {characterEntries.Count}");

            if (entries.Count == 0)
            {
                trigger.Reply("No valid gathering bounty candidates in this zone.");
                return;
            }

            var grouped = entries
                .GroupBy(entry => entry.JobId)
                .Select(group => new
                {
                    JobName = group.First().JobName,
                    BountyCount = group.Count(),
                    CharacterCount = group.Count(entry => entry.CharacterCanHarvest),
                    MaxCharacterLevel = group.Where(entry => entry.CharacterCanHarvest)
                        .Select(entry => entry.LevelMin)
                        .DefaultIfEmpty(0)
                        .Max(),
                    Examples = group.Where(entry => entry.CharacterCanHarvest)
                        .OrderByDescending(entry => entry.LevelMin)
                        .ThenBy(entry => entry.ItemName)
                        .Take(5)
                        .ToList()
                })
                .OrderByDescending(group => group.CharacterCount)
                .ThenByDescending(group => group.BountyCount)
                .ThenBy(group => group.JobName)
                .ToList();

            foreach (var group in grouped)
            {
                var maxCharacterLevel = group.MaxCharacterLevel > 0 ? group.MaxCharacterLevel.ToString() : "-";
                trigger.Reply($"- {group.JobName}: perso {group.CharacterCount}, bounty {group.BountyCount}, max perso {maxCharacterLevel}");

                if (group.Examples.Count > 0)
                {
                    var examples = group.Examples.Select(entry => $"{entry.ItemName} ({entry.ItemId}, lvl {entry.LevelMin})");
                    trigger.Reply($"  -> {string.Join(", ", examples)}");
                }
            }
        }

        private static GatherPoolEntry BuildGatherPoolEntry(Game.Actors.RolePlay.Characters.Character character,
            BountyZoneItemsResolver.HarvestableItemTarget target)
        {
            var itemName = ItemManager.Instance.TryGetTemplate(target.ItemId)?.Name ?? $"Item#{target.ItemId}";
            var jobTemplate = JobManager.Instance.GetJobTemplate(target.JobId);
            var jobName = jobTemplate?.Name ?? $"Job {target.JobId}";
            var characterJobLevel = ResolveCharacterJobLevel(character, target.JobId);

            return new GatherPoolEntry
            {
                ItemId = target.ItemId,
                ItemName = itemName,
                JobId = target.JobId,
                JobName = jobName,
                LevelMin = target.LevelMin,
                CharacterJobLevel = characterJobLevel,
                CharacterCanHarvest = characterJobLevel >= target.LevelMin
            };
        }

        private static int ResolveCharacterJobLevel(Game.Actors.RolePlay.Characters.Character character, int jobId)
        {
            var job = character?.Jobs?.FirstOrDefault(entry => entry.Id == jobId);
            return job?.Level ?? 0;
        }

        private class GatherPoolEntry
        {
            public int ItemId { get; set; }
            public string ItemName { get; set; }
            public int JobId { get; set; }
            public string JobName { get; set; }
            public int LevelMin { get; set; }
            public int CharacterJobLevel { get; set; }
            public bool CharacterCanHarvest { get; set; }
        }
    }

    /// <summary>
    /// Abandon an active bounty contract.
    /// Usage: .bounty abandon [slotId|all]
    /// </summary>
    public class BountyAbandonCommand : InGameSubCommand
    {
        public BountyAbandonCommand()
        {
            Aliases = new[] { "abandon", "cancel", "forfeit" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Abandon an active bounty contract (PvP or other). 'all' abandons every active contract.";
            ParentCommandType = typeof(BountyCommand);

            AddParameter<string>("target", "t", "Slot ID number, or 'all' for every active contract", "all");
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var target = (trigger.Get<string>("target") ?? "all").Trim().ToLowerInvariant();

            if (target == "all")
            {
                var count = BountyContractLifecycle.Instance.Abandon(character, BountyAbandonRequest.AllActive()).AffectedCount;
                trigger.Reply(count > 0
                    ? $"{count} contrat(s) de prime abandonne(s)."
                    : "Aucun contrat actif a abandonner.");
                return;
            }

            if (!int.TryParse(target, out var slotId) || slotId <= 0)
            {
                trigger.ReplyError("Usage: .bounty abandon [slotId|all]");
                return;
            }

            var slot = BountySlotManager.Instance.GetSlotById(slotId);
            if (slot == null || slot.CharacterId != character.Id || slot.Status != BountySlotStatus.Active)
            {
                trigger.ReplyError("Ce contrat n'existe pas ou n'est pas actif.");
                return;
            }

            if (BountyContractLifecycle.Instance.Abandon(character, BountyAbandonRequest.One(slotId)).Success)
                trigger.Reply($"Contrat {slotId} abandonne : {slot.DisplayName}");
            else
                trigger.ReplyError("Impossible d'abandonner ce contrat.");
        }
    }

    /// <summary>
    /// Backward-compatible player endpoint for older quest-book clients.
    /// New clients use BountyAbandonRequestMessage (9002), but beta.47 still
    /// sends .primeabandon with the session-owned pseudo-quest id.
    /// </summary>
    public class BountyAbandonSelectedCommand : InGameCommand
    {
        public BountyAbandonSelectedCommand()
        {
            Aliases = new[] { "primeabandon" };
            RequiredRole = RoleEnum.Player;
            Description = "Abandon the selected bounty contract from the quest book.";

            AddParameter<int>("questId", "q", "Bounty quest id", 0);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var questId = trigger.Get<int>("questId");
            if (character?.Client == null || !BountyQuestBridge.IsBountyQuestId(questId) ||
                !BountyQuestBridge.TryAbandonSelectedQuest(character.Client, (ushort)questId))
            {
                trigger.ReplyError("Cette prime n'est plus active.");
                return;
            }

            trigger.Reply("Prime abandonnée.");
        }
    }

    /// <summary>
    /// Generate and accept a PvP bounty contract in the current zone.
    /// If the player already has an active PvP contract, displays it instead.
    /// Usage: .bounty pvp
    /// </summary>
    public class BountyPvpCommand : InGameSubCommand
    {
        public BountyPvpCommand()
        {
            Aliases = new[] { "pvp", "war", "guerre" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Generate and accept a PvP bounty contract in current zone";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;

            if (subAreaId <= 0)
            {
                trigger.ReplyError("Vous n'etes pas dans une zone valide.");
                return;
            }

            if (character.AlignmentSide == AlignmentSideEnum.ALIGNMENT_NEUTRAL)
            {
                trigger.ReplyError("Vous devez avoir un alignement (Bonta ou Brakmar).");
                return;
            }

            if (!character.PvPEnabled)
            {
                trigger.ReplyError("Activez vos ailes d'alignement (.wings).");
                return;
            }

            // Check if player already has an active PvP contract
            var existingPvpContract = BountySlotManager.Instance.GetActiveContracts(character)
                .FirstOrDefault(c => c.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt);

            if (existingPvpContract != null)
            {
                DisplayContractInfo(trigger, existingPvpContract, "Vous avez deja une Prime de guerre active :");
                return;
            }

            // Force-refresh the zone to generate fresh PvP slots
            BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);

            // Find an available PvP slot
            var pvpSlot = BountySlotManager.Instance.GetSlotsForZone(character, subAreaId, BountyBoardMode.PvP)
                .FirstOrDefault(s => s.Status == BountySlotStatus.Available && s.ObjectiveTypeEnum == BountyObjectiveType.PvpHunt);

            if (pvpSlot == null)
            {
                trigger.ReplyError("Aucune Prime de guerre disponible dans cette zone.");
                return;
            }

            if (!BountyContractLifecycle.Instance.Accept(character, pvpSlot.Id).Success)
            {
                trigger.ReplyError("Impossible d'accepter la Prime de guerre (contrainte refusee).");
                return;
            }

            var targetRecord = BountyPvpTargetManager.GetTargetForSlot(pvpSlot.Id);
            if (targetRecord != null)
            {
                var breedName = ((PlayableBreedEnum)targetRecord.TargetBreed).ToString();
                trigger.Reply($"Prime de guerre prise, chercher le {breedName} nommé {targetRecord.TargetName}.");
            }
            else
            {
                trigger.Reply("Prime de guerre prise.");
            }
        }

        private static void DisplayContractInfo(GameTrigger trigger, BountySlotRecord slot, string header)
        {
            if (header != null)
                trigger.Reply(header);

            var targetRecord = BountyPvpTargetManager.GetTargetForSlot(slot.Id);

            if (targetRecord != null)
            {
                var breedName = ((PlayableBreedEnum)targetRecord.TargetBreed).ToString();
                trigger.Reply($"Chercher le {breedName} nommé {targetRecord.TargetName}.");
            }
            else
            {
                trigger.Reply($"Contrat: {slot.DisplayName}");
            }
        }
    }

    /// <summary>
    /// Show zone info for bounty system
    /// Usage: .bounty zoneinfo
    /// </summary>
    public class BountyZoneInfoCommand : InGameSubCommand
    {
        public BountyZoneInfoCommand()
        {
            Aliases = new[] { "zoneinfo", "zone" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Show monster info for current zone (bounty targets)";
            ParentCommandType = typeof(BountyCommand);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var subAreaName = character.Map?.SubArea != null ? character.Map.SubArea.Record.Name : "Unknown";
            var subAreaLevel = character.Map?.SubArea != null ? character.Map.SubArea.Record.Level : 0;

            if (subAreaId <= 0)
            {
                trigger.ReplyError("You are not in a valid zone.");
                return;
            }

            var monsters = BountySlotManager.Instance.GetMonstersInZone(subAreaId);

            trigger.ReplyBold($"=== Zone Info: {subAreaName} ===");
            trigger.Reply($"SubArea ID: {subAreaId}");
            trigger.Reply($"Level: {subAreaLevel}");
            trigger.Reply($"Monsters: {monsters.Count} types");

            if (monsters.Count > 0)
            {
                var monsterList = monsters.Take(10).Select(id =>
                {
                    var template = Game.Actors.RolePlay.Monsters.MonsterManager.Instance.GetTemplate(id);
                    return template != null ? $"{template.Name} ({id})" : $"ID:{id}";
                });

                trigger.Reply($"  -> {string.Join(", ", monsterList)}{(monsters.Count > 10 ? "..." : "")}");
            }
        }
    }
}

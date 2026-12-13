using System;
using System.IO;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyRefreshTests
    {
        [Theory]
        [InlineData(20, 0, 0UL)]
        [InlineData(20, 1, 20000UL)]
        [InlineData(20, 3, 20000UL)]
        [InlineData(20, 10, 20000UL)]
        [InlineData(1, 1, 1000UL)]
        [InlineData(200, 1, 200000UL)]
        public void CalculateManualRefreshCost_IsFixedPerZoneLevel(int zoneLevel, int refreshCountSinceReset, ulong expected)
        {
            Assert.Equal(expected, BountySlotManager.CalculateManualRefreshCost(zoneLevel, refreshCountSinceReset));
        }

        [Fact]
        public void ManualRefreshCost_NoLongerEscalatesByThree()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("Settings.BountyRefreshCostPerZoneLevel", source);
            Assert.DoesNotContain("multiplier *= 3UL", source);
            Assert.DoesNotContain("REFRESH_COST_PER_ZONE_LEVEL", source);
        }

        [Theory]
        [InlineData(-1, true)]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        public void Abandonment_IsLimitedToOnePerResetCycle(int abandonCount, bool expected)
        {
            Assert.Equal(expected, BountySlotManager.CanAbandonContract(abandonCount));
        }

        [Fact]
        public void Abandonment_LimitIsPersistedAndResetAfterFiveCompletions()
        {
            var record = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyRefreshStateRecord.cs");
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("public int AbandonCountSinceReset { get; set; }", record);
            Assert.Contains("AbandonCountSinceReset INT NOT NULL DEFAULT 0", manager);
            Assert.Contains("state.AbandonCountSinceReset = counters.ResetTriggered ? 0 : state.AbandonCountSinceReset;", manager);
            Assert.Contains("TryRecordAbandonment(character, slot.SubAreaId);", manager);
            Assert.Contains("MAX_ABANDONMENTS_PER_RESET = 1", manager);
        }

        [Fact]
        public void ActiveContractsIgnoreOfferExpiryTimer()
        {
            var active = new BountySlotRecord
            {
                Status = BountySlotStatus.Active,
                ExpiresAt = DateTime.UtcNow.AddHours(-1)
            };

            Assert.False(active.IsExpired);
        }

        [Fact]
        public void AcceptContract_EnforcesGlobalActiveContractLimit()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("CanAcceptGlobalActiveContractCount(globalActiveCount, reputationRank)", source);
            Assert.Contains("GetGlobalActiveContractLimit(reputationRank)", source);
            Assert.Contains("Settings.BountyGlobalActiveContractLimit", source);
            Assert.Contains("GLOBAL_ACTIVE_BONUS_RANK", source);
            Assert.Contains("contrats de prime actifs au total", source);
        }

        [Fact]
        public void AbandoningOneHuntingSeriesCard_DoesNotResetTheSeries()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");
            var methodStart = source.IndexOf("public bool AbandonContract", StringComparison.Ordinal);
            var methodEnd = source.IndexOf("public int AbandonAllActiveContracts", methodStart, StringComparison.Ordinal);

            Assert.True(methodStart >= 0, "AbandonContract owner was not found.");
            Assert.True(methodEnd > methodStart, "AbandonContract boundary was not found.");

            var method = source.Substring(methodStart, methodEnd - methodStart)
                .Replace("\r\n", "\n");
            Assert.Contains("if (slot.IsHuntingSeriesFinal)", method);
            Assert.Contains("ResetHuntingSeries(character, slot.SubAreaId)", method);
            Assert.Contains("if (slot.IsHuntingSeries)", method);
            Assert.Contains("ReplaceHuntingSeriesContract(character, slot)", method);
            Assert.True(
                method.IndexOf("ResetHuntingSeries(character, slot.SubAreaId)", StringComparison.Ordinal) <
                method.IndexOf("ReplaceHuntingSeriesContract(character, slot)", StringComparison.Ordinal));
        }

        [Fact]
        public void PassiveHarvestCraft_TrackerWiresCharacterEvents()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyHarvestCraftTracker.cs");

            Assert.Contains("_character.HarvestItem += OnHarvestItem", source);
            Assert.Contains("_character.CraftItem += OnCraftItem", source);
            Assert.Contains("BountyContractLifecycle.Instance.Progress(_character, BountyProgressEvent.Harvest(item.Id, quantity))", source);
            Assert.Contains("BountyContractLifecycle.Instance.Progress(_character, BountyProgressEvent.Craft(item.Template.Id, quantity))", source);
        }

        [Fact]
        public void PassiveHarvestCraft_TrackerCreatedAtLogin()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");

            Assert.Contains("BountyHarvestCraftTracker = new BountyHarvestCraftTracker(this);", source);
            Assert.Contains("BountyHarvestCraftTracker.Subscribe();", source);
            Assert.Contains("public BountyHarvestCraftTracker BountyHarvestCraftTracker { get; private set; }", source);
        }

        [Fact]
        public void PassiveHarvestCraft_ManagerRecordsPassiveProgress()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("public void RecordHarvest(Character character, int itemId, int quantity)", source);
            Assert.Contains("public void RecordCraft(Character character, int itemId, int quantity)", source);
            Assert.Contains("ApplyItemTargetProgress(character, contract, target, quantity)", source);
            Assert.Contains("BountyQuestBridge.OnBountyProgressUpdated(character, contract)", source);
            Assert.Contains("CompleteContract(character, contract)", source);
        }

        [Fact]
        public void PassiveHarvestCraft_RespectsConfigToggle()
        {
            var settings = ReadRepositoryFile("server/stump.server.worldserver/Settings.cs");
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("public static bool BountyPassiveHarvestCraftProgress = true", settings);
            Assert.Contains("Settings.BountyPassiveHarvestCraftProgress", manager);
        }

        [Fact]
        public void CraftingRewardCard_StatesReputationBonusAccurately()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyReputationService.cs");

            Assert.Contains("Réputation de zone ×2, XP et kamas normaux, coffre rare minimum.", source);
            Assert.DoesNotContain("Réputation x2 et coffre rare minimum.", source);
        }

        [Fact]
        public void BountyPvpTargetSpawn_SetsPositionBeforeMapEntry()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("bot.Teleport(new ObjectPosition(targetMap, targetCell), false);", source);
            Assert.Contains("if (!targetMap.IsActor(bot))", source);
            Assert.Contains("targetMap.Enter(bot);", source);
            Assert.True(source.IndexOf("bot.Teleport(new ObjectPosition(targetMap, targetCell), false);", StringComparison.Ordinal) <
                        source.IndexOf("if (!targetMap.IsActor(bot))", StringComparison.Ordinal));
            Assert.DoesNotContain("targetMap.Enter(bot);\r\n                bot.Teleport(targetMap, targetCell);", source);
            Assert.DoesNotContain("targetMap.Enter(bot);\n                bot.Teleport(targetMap, targetCell);", source);
        }

        [Fact]
        public void BountyPvpTargetRespawn_ReentersMapEvenWhenBotStayedInWorld()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("var record = GetTargetForSlot(bot.BountySlotId) ?? GetTargetForBot(bot.Id);", source);
            Assert.Contains("if (!targetMap.IsActor(bot))", source);
            Assert.Contains("targetMap.Enter(bot);", source);
            Assert.Contains("if (!bot.IsInWorld)", source);
            Assert.True(source.IndexOf("if (!targetMap.IsActor(bot))", StringComparison.Ordinal) <
                        source.IndexOf("if (!bot.IsInWorld)", StringComparison.Ordinal));
        }

        [Fact]
        public void BountyPvpTargetLogin_RecreatesActiveTargetAfterReconnect()
        {
            var character = ReadRepositoryFile("server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("BountyPvpTargetManager.EnsureActiveTargetsForCharacter(this);", character);
            Assert.Contains("public static void EnsureActiveTargetsForCharacter(Character owner)", manager);
            Assert.Contains("BountySlotManager.Instance.GetActiveContracts(owner)", manager);
            Assert.Contains("slot.ObjectiveTypeEnum != BountyObjectiveType.PvpHunt", manager);
            Assert.Contains("BountySlotManager.Instance.TryEnsurePvpTarget(owner, slot);", manager);
        }

        [Fact]
        public void BountyPvpTargetLogin_DoesNotDuplicateLiveTarget()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("World.Instance.GetCharacter(record.BotCharacterId) as BountyPvpTargetBot", manager);
            Assert.Contains("EnsureTargetInWorld(existingTarget, record);", manager);
            Assert.True(manager.IndexOf("EnsureTargetInWorld(existingTarget, record);", StringComparison.Ordinal) <
                        manager.IndexOf("if (SpawnTarget(owner, slot) == null)", StringComparison.Ordinal));
        }

        [Fact]
        public void HuntingSeries_InvalidState_DeletesPersistedCardsBeforeRedraw()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");
            var ensureStart = manager.IndexOf("private BountyHuntingSeriesState EnsureHuntingSeriesState", StringComparison.Ordinal);
            var deleteCards = manager.IndexOf("DeleteHuntingSeriesSlots(character, zoneSubAreaId);", ensureStart, StringComparison.Ordinal);
            var deleteState = manager.IndexOf("BountyHuntingSeriesService.Delete(character.Id, areaId);", ensureStart, StringComparison.Ordinal);

            Assert.True(ensureStart >= 0, "Hunting-series state owner was not found.");
            Assert.True(deleteCards >= 0, "Invalid-state card cleanup was not found.");
            Assert.True(deleteState > deleteCards, "Persisted cards must be deleted before the series state is redrawn.");
            Assert.Contains("current.All(slot => slot.ScopeSubAreaId == expectedScopeSubAreaId)", manager);
        }

        [Fact]
        public void BountyTurnIn_PersistsInventoryAndProgressInOneTransaction()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");
            var turnIn = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyTurnInService.cs");

            Assert.Contains("internal bool PersistTurnInAtomic(Character character, BountySlotRecord slot)", manager);
            Assert.Contains("using (var transaction = Database.GetTransaction())", manager);
            Assert.Contains("character.Inventory.Save(Database, false);", manager);
            Assert.Contains("Database.Update(slot);", manager);
            Assert.Contains("BountySlotManager.Instance.PersistTurnInAtomic(character, slot)", turnIn);
            Assert.DoesNotContain("BountySlotManager.Instance.UpdateSlotRecord(slot);", turnIn);
        }

        [Fact]
        public void CompletedTreasureReward_IsPersistedAndRetriedInsteadOfBeingDropped()
        {
            var record = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotRecord.cs");
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");

            Assert.Contains("public bool TreasureRewardGranted", record);
            Assert.Contains("COLUMN_NAME = 'TreasureRewardGranted'", manager);
            Assert.Contains("contract.TreasureRewardGranted = isWarBounty;", manager);
            Assert.Contains("RetryPendingTreasureRewards(character, slots);", manager);
            Assert.Contains("if (HasPendingTreasureReward(slots))", manager);
            Assert.Contains("BountyTreasureRewardService.TryGiveTreasure(character, contract)", manager);
        }

        [Fact]
        public void MapLeave_DoesNotRemoveClientForBotCharacters()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Maps/Map.cs");

            Assert.Contains("if (actor is Character && !(actor is BotCharacter))", source);
        }



        [Fact]
        public void BountyPvpAggression_UsesDedicatedFightAndCompanionActor()
        {
            var handler = ReadRepositoryFile("server/stump.server.worldserver/Handlers/Context/ContextFightHandler.cs");
            var fightManager = ReadRepositoryFile("server/stump.server.worldserver/game/fights/FightManager.cs");
            var fight = ReadRepositoryFile("server/stump.server.worldserver/game/fights/Agression/FightBountyPvpAgression.cs");
            var team = ReadRepositoryFile("server/stump.server.worldserver/game/fights/Teams/FightBountyPvpTargetTeam.cs");

            Assert.Contains("FightManager.Instance.CreateBountyPvpFight", handler);
            Assert.Contains("new CompanionActor(", handler);
            Assert.Contains("IsInManualMode = false", handler);
            Assert.Contains("pvpBot.Map.Leave(pvpBot);", handler);
            Assert.DoesNotContain("pvpBot.CreateBountyPvpTargetFighter", handler);
            Assert.Contains("public FightBountyPvpAgression CreateBountyPvpFight", fightManager);
            Assert.Contains("public class FightBountyPvpAgression", fight);
            Assert.Contains("public class FightBountyPvpTargetTeam : FightTeamWithLeader<FightActor>", team);
        }

        [Fact]
        public void BountyPvpMessages_UseRoleplayWording()
        {
            var commands = ReadRepositoryFile("server/stump.server.worldserver/Commands/Commands/BountyCommands.cs");
            var inventory = ReadRepositoryFile("server/stump.server.worldserver/Handlers/Inventory/InventoryItemsHandler.cs");

            Assert.Contains("Prime de guerre prise, chercher le {breedName} nommé {targetRecord.TargetName}.", commands);
            Assert.Contains("Chercher le {breedName} nommé {targetRecord.TargetName}.", commands);
            Assert.DoesNotContain("Prime de guerre acceptee !", commands);
            Assert.DoesNotContain("Cible: {targetRecord.TargetName}", commands);
            Assert.DoesNotContain("Position: map {targetRecord.TargetMapId}", commands);
            Assert.Contains("Votre cible a été localisé en [{coords.X},{coords.Y}].", inventory);
            Assert.DoesNotContain("Votre cible se trouve en {coords.X},{coords.Y}.", inventory);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}

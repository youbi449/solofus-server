using Newtonsoft.Json.Linq;
using System.Linq;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyBoardDialogBuilderTests
    {
        /// <summary>
        /// A slot with no DB backing: all setters are public, so we can build one
        /// in memory to exercise <see cref="BountyBoardDialogBuilder.BuildCardJson"/>.
        /// </summary>
        private static BountySlotRecord MakeSlot(BountyRarity rarity, BountyObjectiveType objectiveType,
            int targetId, int targetCount, int currentCount = 0)
        {
            var slot = new BountySlotRecord
            {
                Id = 42,
                Rarity = rarity,
                ObjectiveType = (int)objectiveType,
                TargetId = targetId,
                TargetCount = targetCount,
                CurrentCount = currentCount,
                Status = BountySlotStatus.Available
            };
            slot.Targets = new System.Collections.Generic.List<BountyTarget>
            {
                new BountyTarget(targetId, targetCount) { CurrentCount = currentCount }
            };
            return slot;
        }

        private static BountySlotRecord MakeMultiTargetSlot(BountyRarity rarity,
            params (int monsterId, int target, int current)[] targets)
        {
            var slot = new BountySlotRecord
            {
                Id = 43,
                Rarity = rarity,
                ObjectiveType = (int)BountyObjectiveType.HarvestItems,
                TargetId = targets[0].monsterId,
                TargetCount = 0,
                CurrentCount = 0,
                Status = BountySlotStatus.Active
            };
            var list = new System.Collections.Generic.List<BountyTarget>();
            foreach (var (monsterId, target, current) in targets)
                list.Add(new BountyTarget(monsterId, target) { CurrentCount = current });
            slot.Targets = list;
            return slot;
        }

        private static BountyCompletionReward Reward(ulong kamas, long xp)
        {
            return new BountyCompletionReward(BountyRarity.Rare, 50, xp, kamas);
        }

        [Fact]
        public void BuildCardJson_AcceptContract_HasRarityKindObjectiveRewards()
        {
            var slot = MakeSlot(BountyRarity.Rare, BountyObjectiveType.HarvestItems, 3167, 5);
            var reward = Reward(1200, 450);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: false, objectiveType: "HarvestItems",
                objective: "Rapporter 5x Blé", progress: null);

            Assert.Equal("Rare", (string)card["rarity"]);
            Assert.Equal("accept", (string)card["kind"]);
            Assert.Equal("Rapporter 5x Blé", (string)card["objective"]);
            Assert.Equal(false, (bool)card["milestone"]);
            Assert.Null(card["checkpoint"]);
            Assert.Equal("HarvestItems", (string)card["objectiveType"]);
            Assert.Equal(3167, (int)card["targets"][0]["id"]);
            Assert.Equal("item", (string)card["targets"][0]["kind"]);
            Assert.False(string.IsNullOrWhiteSpace((string)card["targets"][0]["name"]));
            Assert.Equal(1200L, (long)card["rewards"]["kamas"]);
            Assert.Equal(450L, (long)card["rewards"]["xp"]);
            Assert.Equal("Trésor modeste", (string)card["rewards"]["treasure"]);
            Assert.Null(card["progress"]);
        }

        [Theory]
        [InlineData(BountyRarity.Common, "Trésor poussiéreux")]
        [InlineData(BountyRarity.Rare, "Trésor modeste")]
        [InlineData(BountyRarity.Epic, "Trésor radieux")]
        [InlineData(BountyRarity.Legendary, "Trésor légendaire")]
        public void BuildCardJson_TreasureNameFollowsRarity(BountyRarity rarity, string expectedTreasure)
        {
            var slot = MakeSlot(rarity, BountyObjectiveType.DefeatMonsters, 31, 3);
            var reward = Reward(500, 100);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: false, objectiveType: "DefeatMonsters",
                objective: "Vaincre 3x Bouftou", progress: null);

            Assert.Equal(expectedTreasure, (string)card["rewards"]["treasure"]);
            Assert.Equal(rarity.ToString(), (string)card["rarity"]);
            Assert.Equal("monster", (string)card["targets"][0]["kind"]);
            Assert.False(string.IsNullOrWhiteSpace((string)card["targets"][0]["name"]));
        }

        [Fact]
        public void BuildCardJson_TurnInContract_HasProgressAndNoTreasure()
        {
            var slot = MakeSlot(BountyRarity.Rare, BountyObjectiveType.HarvestItems, 3167, 5, currentCount: 3);
            slot.Status = BountySlotStatus.Active;
            var reward = Reward(1200, 450);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: true, objectiveType: "HarvestItems",
                objective: "Rapporter 5x Blé", progress: "3/5");

            Assert.Equal("turnin", (string)card["kind"]);
            Assert.Equal("3/5", (string)card["progress"]);
            // Turn-in cards must not advertise a treasure (it was already granted at accept time)
            Assert.Null(card["rewards"]["treasure"]);
            Assert.Equal(1200L, (long)card["rewards"]["kamas"]);
            Assert.Equal(450L, (long)card["rewards"]["xp"]);
        }

        [Fact]
        public void BuildCardJson_NullObjective_YieldsEmptyStringNotNull()
        {
            var slot = MakeSlot(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 31, 1);
            var reward = Reward(100, 10);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: false, objectiveType: null,
                objective: null, progress: null);

            Assert.Equal(string.Empty, (string)card["objective"]);
            // objectiveType falls back to the slot's own enum when null
            Assert.Equal("DefeatMonsters", (string)card["objectiveType"]);
            Assert.Null(card["progress"]);
        }

        [Fact]
        public void BuildCardJson_ZeroReward_StillEmitsKamasAndXpFields()
        {
            var slot = MakeSlot(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 31, 1);
            var reward = new BountyCompletionReward(BountyRarity.Common, 1, 0, 0);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: false, objectiveType: "DefeatMonsters",
                objective: "Vaincre 1x Bouftou", progress: null);

            Assert.Equal(0L, (long)card["rewards"]["kamas"]);
            Assert.Equal(0L, (long)card["rewards"]["xp"]);
        }

        [Fact]
        public void BuildCardJson_CycleMilestone_ExposesCheckpoint()
        {
            var slot = MakeSlot(BountyRarity.Epic, BountyObjectiveType.DefeatMonsters, 31, 8);
            slot.CycleCheckpoint = (int)BountyCycleCheckpoint.Special;
            var reward = Reward(2000, 800);

            var card = BountyBoardDialogBuilder.BuildCardJson(slot, reward,
                isTurnIn: false, objectiveType: "DefeatMonsters",
                objective: "Vaincre 8x Bouftou", progress: null);

            Assert.Equal(true, (bool)card["milestone"]);
            Assert.Equal("special", (string)card["checkpoint"]);
        }

        [Fact]
        public void ResolveCycleCategory_MapsBoardModes()
        {
            Assert.Equal(BountyCycleCategory.Hunting, BountyBoardDialogBuilder.ResolveCycleCategory(BountyBoardMode.Hunting));
            Assert.Equal(BountyCycleCategory.Crafting, BountyBoardDialogBuilder.ResolveCycleCategory(BountyBoardMode.Crafting));
            Assert.Equal(BountyCycleCategory.War, BountyBoardDialogBuilder.ResolveCycleCategory(BountyBoardMode.PvP));
            Assert.Null(BountyBoardDialogBuilder.ResolveCycleCategory(BountyBoardMode.Gathering));
            Assert.Null(BountyBoardDialogBuilder.ResolveCycleCategory(null));
        }

        [Fact]
        public void BuildModeTabReplies_ExposesAllAvailableCategoriesInsideTheContractGrid()
        {
            var replies = BountyBoardDialogBuilder.BuildModeTabReplies(5, includePvp: true);

            Assert.Equal(new[] { 5, 6, 7 }, replies.Select(reply => reply.ReplyId));
            Assert.Equal(
                new[] { "Hunting", "Crafting", "PvP" },
                replies.Select(reply => (string)reply.ActionJson["mode"]));
            Assert.All(replies, reply => Assert.Equal("bounty:board:mode", (string)reply.ActionJson["type"]));
        }

        [Fact]
        public void ModeWithOnlyAnActiveContract_OpensTheBoardInsteadOfLoopingToUnavailable()
        {
            Assert.False(BountyBoardDialogBuilder.ShouldBuildModeUnavailable(
                availableCount: 0,
                activeTurnInCount: 0,
                hasActiveContracts: true));
        }

        [Fact]
        public void EmptyModeWithoutAnActiveContract_RemainsUnavailable()
        {
            Assert.True(BountyBoardDialogBuilder.ShouldBuildModeUnavailable(
                availableCount: 0,
                activeTurnInCount: 0,
                hasActiveContracts: false));
        }

        [Fact]
        public void SelectInProgressHuntingSlots_KeepsActiveSeriesKillsOnTheBoard()
        {
            var activeHunt = MakeSlot(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 34, 7);
            activeHunt.Id = 715;
            activeHunt.Status = BountySlotStatus.Active;
            activeHunt.CycleRoute = "HUNTING_SERIES";
            activeHunt.SeriesBatch = 1;

            var expiredAvailable = MakeSlot(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 46, 5);
            expiredAvailable.Id = 714;
            expiredAvailable.Status = BountySlotStatus.Available;
            expiredAvailable.CycleRoute = "HUNTING_SERIES";

            var craft = MakeSlot(BountyRarity.Rare, BountyObjectiveType.CraftItems, 331, 6);
            craft.Id = 800;
            craft.Status = BountySlotStatus.Active;

            var selected = BountyBoardDialogBuilder.SelectInProgressHuntingSlots(
                new[] { expiredAvailable, activeHunt, craft });

            Assert.Single(selected);
            Assert.Equal(715, selected[0].Id);
        }

        [Fact]
        public void BuildCardJson_ActiveHuntingProgress_UsesActiveKind()
        {
            var slot = MakeSlot(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 34, 7, currentCount: 2);
            slot.CycleRoute = "HUNTING_SERIES";
            var card = BountyBoardDialogBuilder.BuildCardJson(slot, Reward(400, 100),
                isTurnIn: false, objectiveType: "DefeatMonsters",
                objective: "Vaincre 7x Boufton", progress: "2 / 7", cardKind: "active");

            Assert.Equal("active", (string)card["kind"]);
            Assert.Equal("2 / 7", (string)card["progress"]);
        }

        [Fact]
        public void ActiveContractDetection_OnlyUsesSlotsFromTheSelectedMode()
        {
            var activeHunting = MakeSlot(BountyRarity.Common,
                BountyObjectiveType.DefeatMonsters, 100, 1);
            activeHunting.Status = BountySlotStatus.Active;

            Assert.True(BountyBoardDialogBuilder.ContainsActiveContract(new[] { activeHunting }));
            Assert.False(BountyBoardDialogBuilder.ContainsActiveContract(
                System.Array.Empty<BountySlotRecord>()));
        }

        [Theory]
        [InlineData(BountyCycleCheckpoint.Choice, true)]
        [InlineData(BountyCycleCheckpoint.ChoiceDeferred, true)]
        [InlineData(BountyCycleCheckpoint.None, false)]
        public void DeferredRouteChoice_IsMandatoryOnTheNextRecruiterVisit(
            BountyCycleCheckpoint checkpoint, bool expected)
        {
            var state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
                null, checkpoint, 0);

            Assert.Equal(expected, BountyBoardDialogBuilder.ShouldOpenCycleChoice(state));
        }

        [Fact]
        public void CycleChoiceMessage_ExplainsThatDeferredProgressWillBeRecovered()
        {
            var state = new BountyCycleState(1, 18, BountyCycleCategory.Hunting, 3,
                null, BountyCycleCheckpoint.Choice, 0, deferredCompletions: 3);

            var message = BountyBoardDialogBuilder.BuildCycleChoiceMessage(state);

            Assert.Contains("3 progressions sont en attente", message);
            Assert.Contains("récupérées après votre choix", message);
        }
    }
}

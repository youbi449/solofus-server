using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyZoneMilestoneTests
    {
        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(9, false)]
        [InlineData(10, true)]
        [InlineData(11, false)]
        [InlineData(19, false)]
        [InlineData(20, true)]
        public void IsZoneMilestoneCompletionCount_TriggersEveryTenZoneCompletions(int completedCount, bool expected)
        {
            var result = BountySlotManager.IsZoneMilestoneCompletionCount(completedCount);

            Assert.Equal(expected, result);
        }

        [Theory]
        [InlineData(BountyBoardMode.Hunting, true)]
        [InlineData(BountyBoardMode.Gathering, false)]
        [InlineData(BountyBoardMode.Crafting, false)]
        [InlineData(BountyBoardMode.Mixed, false)]
        [InlineData(BountyBoardMode.PvP, false)]
        public void CanOfferZoneMilestoneForBoard_OnlyAllowsHuntingBoard(BountyBoardMode boardMode, bool expected)
        {
            var completedContract = new BountySlotRecord
            {
                BoardMode = boardMode
            };

            Assert.Equal(expected, BountySlotManager.CanOfferZoneMilestoneForBoard(completedContract));
        }

        [Fact]
        public void CanOfferZoneMilestoneForBoard_RejectsLegacyContractWithoutBoardMode()
        {
            Assert.False(BountySlotManager.CanOfferZoneMilestoneForBoard(new BountySlotRecord()));
        }

        [Fact]
        public void IsInvalidBoardModeObjectiveSlot_RejectsDungeonContractOnPvpBoard()
        {
            var slot = new BountySlotRecord
            {
                BoardMode = BountyBoardMode.PvP,
                ObjectiveType = (int)BountyObjectiveType.DefeatDungeon
            };

            Assert.True(BountySlotManager.IsInvalidBoardModeObjectiveSlot(slot));
        }

        [Theory]
        [InlineData(BountyObjectiveType.PvpHunt)]
        [InlineData(BountyObjectiveType.PvpKolizeum1v1)]
        [InlineData(BountyObjectiveType.PvpKolizeum3v3)]
        public void IsInvalidBoardModeObjectiveSlot_AllowsWarObjectivesOnPvpBoard(BountyObjectiveType objectiveType)
        {
            var slot = new BountySlotRecord
            {
                BoardMode = BountyBoardMode.PvP,
                ObjectiveType = (int)objectiveType
            };

            Assert.False(BountySlotManager.IsInvalidBoardModeObjectiveSlot(slot));
        }

        [Fact]
        public void GetAllowedObjectiveTypesForBoardMode_PvpBoardAllowsThreeWarTypes()
        {
            var types = BountySlotManager.GetAllowedObjectiveTypesForBoardMode(
                BountyBoardMode.PvP,
                BountyRarity.Rare,
                hasMonsters: false,
                hasHarvestables: false,
                hasCraftables: false,
                hasDungeon: false);

            Assert.Contains(BountyObjectiveType.PvpHunt, types);
            Assert.Contains(BountyObjectiveType.PvpKolizeum1v1, types);
            Assert.Contains(BountyObjectiveType.PvpKolizeum3v3, types);
            Assert.Equal(3, types.Count);
        }

        [Fact]
        public void GetAllowedObjectiveTypesForBoardMode_MixedBoardDoesNotOfferHarvest()
        {
            var types = BountySlotManager.GetAllowedObjectiveTypesForBoardMode(
                BountyBoardMode.Mixed,
                BountyRarity.Rare,
                hasMonsters: true,
                hasHarvestables: true,
                hasCraftables: true,
                hasDungeon: false);

            Assert.DoesNotContain(BountyObjectiveType.HarvestItems, types);
            Assert.Contains(BountyObjectiveType.DefeatMonsters, types);
            Assert.Contains(BountyObjectiveType.CraftItems, types);
        }

        [Fact]
        public void GetAllowedObjectiveTypesForBoardMode_GatheringBoardIsEmpty()
        {
            var types = BountySlotManager.GetAllowedObjectiveTypesForBoardMode(
                BountyBoardMode.Gathering,
                BountyRarity.Rare,
                hasMonsters: true,
                hasHarvestables: true,
                hasCraftables: true,
                hasDungeon: false);

            Assert.Empty(types);
        }

        [Fact]
        public void IsRetiredHarvestSlot_MatchesHarvestContractsAndGatheringBoard()
        {
            Assert.True(BountySlotManager.IsRetiredHarvestSlot(new BountySlotRecord
            {
                ObjectiveType = (int)BountyObjectiveType.HarvestItems
            }));
            Assert.True(BountySlotManager.IsRetiredHarvestSlot(new BountySlotRecord
            {
                BoardMode = BountyBoardMode.Gathering,
                ObjectiveType = (int)BountyObjectiveType.CraftItems
            }));
            Assert.False(BountySlotManager.IsRetiredHarvestSlot(new BountySlotRecord
            {
                BoardMode = BountyBoardMode.Hunting,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters
            }));
        }

        [Fact]
        public void GetBoardSlotCountForMode_PvpBoardShowsFourOffers()
        {
            Assert.Equal(BountySlotManager.CONTRACTS_PER_CATEGORY_BOARD,
                BountySlotManager.GetBoardSlotCountForMode(0, BountyBoardMode.PvP));
        }

        [Theory]
        [InlineData(BountyObjectiveType.PvpHunt)]
        [InlineData(BountyObjectiveType.PvpKolizeum1v1)]
        [InlineData(BountyObjectiveType.PvpKolizeum3v3)]
        public void GetMaxContractsPerBoard_WarObjectiveAllowsFourOnlyOnPvpBoard(BountyObjectiveType objectiveType)
        {
            Assert.Equal(1, BountySlotManager.GetMaxContractsPerBoard(objectiveType));
            Assert.Equal(1, BountySlotManager.GetMaxContractsPerBoard(objectiveType, BountyBoardMode.Mixed));
            Assert.Equal(BountySlotManager.CONTRACTS_PER_CATEGORY_BOARD,
                BountySlotManager.GetMaxContractsPerBoard(objectiveType, BountyBoardMode.PvP));
        }

        [Theory]
        [InlineData(BountyObjectiveType.PvpKolizeum1v1, 1)]
        [InlineData(BountyObjectiveType.PvpKolizeum3v3, 3)]
        [InlineData(BountyObjectiveType.PvpHunt, 0)]
        public void GetKolizeumModeForObjective_ReturnsExpectedMode(BountyObjectiveType objectiveType, int expectedMode)
        {
            Assert.Equal(expectedMode, BountySlotManager.GetKolizeumModeForObjective(objectiveType));
        }
    }
}

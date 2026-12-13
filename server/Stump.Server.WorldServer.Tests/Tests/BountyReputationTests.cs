using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyReputationTests
    {
        [Theory]
        [InlineData(0, 0)]
        [InlineData(79, 0)]
        [InlineData(80, 1)]
        [InlineData(199, 1)]
        [InlineData(200, 2)]
        [InlineData(6000, 10)]
        [InlineData(999999, 10)]
        public void GetRankForXp_UsesConfiguredThresholds(int xp, int expectedRank)
        {
            Assert.Equal(expectedRank, BountyReputationService.GetRankForXp(xp));
        }

        [Theory]
        [InlineData(BountyRarity.Common, BountyObjectiveType.DefeatMonsters, 30)]
        [InlineData(BountyRarity.Rare, BountyObjectiveType.HarvestItems, 65)]
        [InlineData(BountyRarity.Epic, BountyObjectiveType.CraftItems, 200)]
        [InlineData(BountyRarity.Legendary, BountyObjectiveType.DefeatDungeon, 195)]
        public void GetXpReward_CombinesRarityAndObjectiveBonus(BountyRarity rarity, BountyObjectiveType type, int expected)
        {
            var slot = new BountySlotRecord
            {
                Rarity = rarity,
                ObjectiveType = (int)type
            };

            Assert.Equal(expected, BountyReputationService.GetXpReward(slot));
        }

        [Theory]
        [InlineData(0, 85, 15, 0, 0)]
        [InlineData(2, 72, 24, 4, 0)]
        [InlineData(4, 58, 32, 10, 0)]
        [InlineData(6, 46, 36, 16, 2)]
        [InlineData(8, 34, 38, 23, 5)]
        [InlineData(10, 20, 40, 25, 15)]
        public void GetRarityWeights_UsesReputationRankBands(int rank, int common, int rare, int epic, int legendary)
        {
            var weights = BountyReputationService.GetRarityWeights(rank);

            Assert.Equal(common, weights.Common);
            Assert.Equal(rare, weights.Rare);
            Assert.Equal(epic, weights.Epic);
            Assert.Equal(legendary, weights.Legendary);
            Assert.Equal(100, weights.Total);
        }

        [Fact]
        public void GetRarityWeights_UnlocksHighRaritiesWithReputation()
        {
            var previous = BountyReputationService.GetRarityWeights(0);

            Assert.Equal(0, previous.Epic);
            Assert.Equal(0, previous.Legendary);
            Assert.Equal(0, BountyReputationService.GetRarityWeights(1).Epic);
            Assert.True(BountyReputationService.GetRarityWeights(2).Epic > 0);
            Assert.Equal(0, BountyReputationService.GetRarityWeights(4).Legendary);
            Assert.True(BountyReputationService.GetRarityWeights(5).Legendary > 0);

            for (var rank = 1; rank <= BountyReputationService.MaxRank; rank++)
            {
                var current = BountyReputationService.GetRarityWeights(rank);

                Assert.Equal(100, current.Total);
                Assert.True(current.Common <= previous.Common);
                Assert.True(current.Rare >= previous.Rare);
                Assert.True(current.Epic >= previous.Epic);
                Assert.True(current.Legendary >= previous.Legendary);

                previous = current;
            }
        }

        [Fact]
        public void Progress_CapsFreeRefreshCredits()
        {
            var progress = new BountyReputationProgress(1, 1, 0, 0, 99);

            Assert.Equal(BountyReputationService.MaxFreeRefreshCredits, progress.FreeRefreshCredits);
        }

        [Fact]
        public void InitialFreeRefreshCredit_StartsAtOne()
        {
            var progress = new BountyReputationProgress(1, 1, 0, 0, BountyReputationService.InitialFreeRefreshCredits);

            Assert.Equal(1, progress.FreeRefreshCredits);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(3, 5)]
        [InlineData(8, 5)]
        [InlineData(9, 10)]
        [InlineData(10, 10)]
        public void GetRewardBonusPercent_CapsAtTenPercent(int rank, int expected)
        {
            Assert.Equal(expected, BountyReputationService.GetRewardBonusPercent(rank));
        }

        [Theory]
        [InlineData(1000, 0, 1000)]
        [InlineData(1000, 3, 1050)]
        [InlineData(1000, 9, 1100)]
        [InlineData(1000, 10, 1100)]
        public void ApplyRewardBonus_AppliesZoneRankBonusToRewards(long baseValue, int rank, long expected)
        {
            Assert.Equal(expected, BountyReputationService.ApplyRewardBonus(baseValue, rank));
            Assert.Equal((ulong)expected, BountyReputationService.ApplyRewardBonus((ulong)baseValue, rank));
        }

        [Theory]
        [InlineData(0, 4)]
        [InlineData(5, 4)]
        [InlineData(6, 5)]
        [InlineData(10, 5)]
        public void GetBoardSlotCount_AddsFifthSlotAtRankSix(int rank, int expected)
        {
            Assert.Equal(expected, BountyReputationService.GetBoardSlotCount(rank));
        }

        [Theory]
        [InlineData(3, 0, true)]
        [InlineData(4, 5, false)]
        [InlineData(4, 6, true)]
        [InlineData(5, 10, false)]
        public void ActiveContractLimit_FollowsTheVisibleBoardProgression(
            int activeContractCount,
            int reputationRank,
            bool expected)
        {
            Assert.Equal(
                expected,
                BountySlotManager.CanAcceptActiveContractCount(activeContractCount, reputationRank));
        }

        [Theory]
        [InlineData(0, 0, true)]
        [InlineData(3, 0, true)]
        [InlineData(4, 0, false)]
        [InlineData(4, 4, false)]
        [InlineData(4, 5, true)]
        [InlineData(5, 5, false)]
        [InlineData(5, 10, false)]
        public void GlobalActiveContractLimit_UsesBaseCapAndZoneRankBonus(
            int totalActiveContractCount,
            int reputationRank,
            bool expected)
        {
            Assert.Equal(
                expected,
                BountySlotManager.CanAcceptGlobalActiveContractCount(totalActiveContractCount, reputationRank));
        }

        [Theory]
        [InlineData(0, 4)]
        [InlineData(4, 4)]
        [InlineData(5, 5)]
        [InlineData(10, 5)]
        public void GlobalActiveContractLimit_ResolvesBaseAndBonus(int reputationRank, int expectedLimit)
        {
            Assert.Equal(expectedLimit, BountySlotManager.GetGlobalActiveContractLimit(reputationRank));
        }

        [Fact]
        public void ApplyBoardRarityGuarantees_ForcesMilestoneEpicAtEliteRank()
        {
            var rarities = new[] { BountyRarity.Common, BountyRarity.Rare, BountyRarity.Common, BountyRarity.Rare };
            var progress = new BountyReputationProgress(1, 1, BountyReputationService.GetXpForRank(8), 9, 0);

            BountyReputationService.ApplyBoardRarityGuarantees(rarities, progress);

            Assert.Equal(BountyRarity.Epic, rarities[0]);
        }

        [Fact]
        public void ApplyBoardRarityGuarantees_ForcesMilestoneLegendaryAtRankTen()
        {
            var rarities = new[] { BountyRarity.Common, BountyRarity.Rare, BountyRarity.Epic, BountyRarity.Rare };
            var progress = new BountyReputationProgress(1, 1, BountyReputationService.GetXpForRank(10), 9, 0);

            BountyReputationService.ApplyBoardRarityGuarantees(rarities, progress);

            Assert.Equal(BountyRarity.Legendary, rarities[0]);
        }

        [Theory]
        [InlineData(5, 0, BountyRarity.Rare)]
        [InlineData(7, 1, BountyRarity.Epic)]
        [InlineData(8, 0, BountyRarity.Epic)]
        [InlineData(10, 0, BountyRarity.Legendary)]
        public void GetContractKindForSlot_KeepsContractsStandard(int rank, int slotIndex, BountyRarity rarity)
        {
            var progress = new BountyReputationProgress(1, 1, BountyReputationService.GetXpForRank(rank), 9, 0);

            Assert.Equal(BountyContractKind.Standard, BountyReputationService.GetContractKindForSlot(progress, slotIndex, rarity));
        }

        [Theory]
        [InlineData(1, BountyRarity.Rare, 1)]
        [InlineData(2, BountyRarity.Rare, 1)]
        [InlineData(3, BountyRarity.Rare, 2)]
        [InlineData(4, BountyRarity.Epic, 1)]
        [InlineData(5, BountyRarity.Epic, 1)]
        [InlineData(6, BountyRarity.Epic, 1)]
        [InlineData(7, BountyRarity.Epic, 2)]
        [InlineData(8, BountyRarity.Legendary, 1)]
        [InlineData(9, BountyRarity.Legendary, 1)]
        [InlineData(10, BountyRarity.Legendary, 2)]
        public void RankRewardTreasureProgression_EscalatesRarityAndQuantity(int rank, BountyRarity expectedRarity, int expectedQuantity)
        {
            Assert.Equal(expectedRarity, BountyReputationService.GetRankRewardTreasureRarity(rank));
            Assert.Equal(expectedQuantity, BountyReputationService.GetRankRewardTreasureQuantity(rank));
        }

        [Fact]
        public void BuildRewardCategoryPayloads_ExposesBannerTabsForAllContractModes()
        {
            var categories = BountyReputationService.BuildRewardCategoryPayloads(3)
                .Cast<Dictionary<string, object>>()
                .ToArray();

            Assert.Equal(3, categories.Length);
            Assert.Contains(categories, category => (string)category["id"] == "hunting");
            Assert.Contains(categories, category => (string)category["id"] == "crafting");
            Assert.Contains(categories, category => (string)category["id"] == "mixed");
            Assert.All(categories, category => Assert.NotEmpty((object[])category["lines"]));
        }

        [Fact]
        public void BuildUiOverlayTargetIds_CompactMode_SendsOnlyCurrentSubArea()
        {
            var ids = BountyReputationService.BuildUiOverlayTargetIds(95, 18, includeAreaAlias: false);

            var id = Assert.Single(ids);
            Assert.Equal<uint>(95, id);
        }

        [Fact]
        public void BuildUiOverlayTargetIds_FullMode_KeepsAreaFallback()
        {
            var ids = BountyReputationService.BuildUiOverlayTargetIds(95, 18, includeAreaAlias: true);

            Assert.Equal(2, ids.Count);
            Assert.Contains<uint>(95, ids);
            Assert.Contains<uint>(18, ids);
        }

        [Theory]
        [InlineData(0, 3000, 20, 4000, 20, false)]
        [InlineData(19, 3000, 20, 4000, 1, false)]
        [InlineData(20, 4000, 60, 5500, 40, false)]
        [InlineData(59, 4000, 60, 5500, 1, false)]
        [InlineData(60, 5500, 150, 7500, 90, false)]
        [InlineData(149, 5500, 150, 7500, 1, false)]
        [InlineData(150, 7500, 300, 10000, 150, false)]
        [InlineData(299, 7500, 300, 10000, 1, false)]
        [InlineData(300, 10000, 300, 10000, 0, true)]
        [InlineData(500, 10000, 300, 10000, 0, true)]
        public void BuildHavenBagChestProgressPayload_ExposesGlobalBountyProgress(
            int completedBounties,
            int currentPods,
            int nextTarget,
            int nextPods,
            int remainingBounties,
            bool isMax)
        {
            var payload = BountyReputationService.BuildHavenBagChestProgressPayload(completedBounties);

            Assert.Equal(completedBounties, payload["completedBounties"]);
            Assert.Equal(currentPods, payload["currentPods"]);
            Assert.Equal(nextTarget, payload["nextTarget"]);
            Assert.Equal(nextPods, payload["nextPods"]);
            Assert.Equal(remainingBounties, payload["remainingBounties"]);
            Assert.Equal(isMax, payload["isMax"]);

            var milestones = ((object[])payload["milestones"])
                .Cast<Dictionary<string, object>>()
                .ToArray();
            Assert.Equal(new[] { 0, 20, 60, 150, 300 }, milestones.Select(item => (int)item["target"]));
            Assert.Equal(new[] { 3000, 4000, 5500, 7500, 10000 }, milestones.Select(item => (int)item["pods"]));
        }

        [Theory]
        [InlineData(BountyContractKind.Standard, 140)]
        [InlineData(BountyContractKind.Priority, 140)]
        [InlineData(BountyContractKind.Epic, 140)]
        [InlineData(BountyContractKind.Elite, 140)]
        [InlineData(BountyContractKind.Legendary, 140)]
        public void GetXpReward_IgnoresLegacyContractKindBonus(BountyContractKind kind, int expected)
        {
            var slot = new BountySlotRecord
            {
                Rarity = BountyRarity.Legendary,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                ContractKind = kind
            };

            Assert.Equal(expected, BountyReputationService.GetXpReward(slot));
        }

        [Fact]
        public void GetXpReward_AppliesMixedBoardReputationBonusOnlyWhenExplicit()
        {
            var legacySlot = new BountySlotRecord
            {
                Rarity = BountyRarity.Common,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters
            };
            var mixedSlot = new BountySlotRecord
            {
                Rarity = BountyRarity.Common,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                BoardMode = BountyBoardMode.Mixed
            };
            var huntingSlot = new BountySlotRecord
            {
                Rarity = BountyRarity.Common,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                BoardMode = BountyBoardMode.Hunting
            };

            Assert.Equal(30, BountyReputationService.GetXpReward(legacySlot));
            Assert.Equal(33, BountyReputationService.GetXpReward(mixedSlot));
            Assert.Equal(30, BountyReputationService.GetXpReward(huntingSlot));
        }

        [Fact]
        public void GetXpReward_DoublesCraftingReputation()
        {
            var craftingSlot = new BountySlotRecord
            {
                Rarity = BountyRarity.Common,
                ObjectiveType = (int)BountyObjectiveType.CraftItems,
                BoardMode = BountyBoardMode.Crafting
            };

            Assert.Equal(90, BountyReputationService.GetXpReward(craftingSlot));
        }

        [Fact]
        public void GetXpReward_CraftingBonusStacksWithMixedBoardBonus()
        {
            var mixedCraftingSlot = new BountySlotRecord
            {
                Rarity = BountyRarity.Common,
                ObjectiveType = (int)BountyObjectiveType.CraftItems,
                BoardMode = BountyBoardMode.Mixed
            };

            Assert.Equal(99, BountyReputationService.GetXpReward(mixedCraftingSlot));
        }

        [Theory]
        [InlineData("PRIORITY", BountyContractKind.Standard)]
        [InlineData("EPIC", BountyContractKind.Standard)]
        [InlineData("ELITE", BountyContractKind.Standard)]
        [InlineData("LEGENDARY", BountyContractKind.Standard)]
        [InlineData("unknown", BountyContractKind.Standard)]
        public void BountySlotRecord_NormalizesPersistedLegacyContractKind(string persisted, BountyContractKind expected)
        {
            var slot = new BountySlotRecord { ContractKindStr = persisted };

            Assert.Equal(expected, slot.ContractKind);
        }

        [Theory]
        [InlineData("MIXED", BountyBoardMode.Mixed)]
        [InlineData("hunting", BountyBoardMode.Hunting)]
        [InlineData("GATHERING", BountyBoardMode.Gathering)]
        [InlineData("CRAFTING", BountyBoardMode.Crafting)]
        [InlineData("PVP", BountyBoardMode.PvP)]
        public void BountySlotRecord_ParsesPersistedBoardMode(string persisted, BountyBoardMode expected)
        {
            var slot = new BountySlotRecord { BoardModeStr = persisted };

            Assert.Equal(expected, slot.BoardMode);
        }

        [Fact]
        public void BountySlotRecord_KeepsUnknownBoardModeNullForLegacySafety()
        {
            var slot = new BountySlotRecord { BoardModeStr = "old" };

            Assert.Null(slot.BoardMode);
            Assert.Null(new BountySlotRecord().BoardMode);
        }
    }
}

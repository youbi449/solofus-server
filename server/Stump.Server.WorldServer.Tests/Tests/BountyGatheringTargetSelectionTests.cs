using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyGatheringTargetSelectionTests
    {
        [Fact]
        public void SelectGatheringTarget_BalancesJobsBeforeResources()
        {
            var targets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(1002, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(1003, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24)
            };

            var random = new SequenceRandom(1, 0);
            var selected = BountySlotManager.SelectGatheringTargetId(targets, rng: random);

            Assert.Equal(2001, selected);
        }

        [Fact]
        public void SelectGatheringTarget_RespectsExclusionsWhenAlternativesExist()
        {
            var targets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24)
            };

            var selected = BountySlotManager.SelectGatheringTargetId(
                targets,
                excludedResourceIds: new HashSet<int> { 2001 },
                rng: new SequenceRandom(0, 0));

            Assert.Equal(1001, selected);
        }

        [Fact]
        public void SelectGatheringTarget_FallsBackWhenAllResourcesAreExcluded()
        {
            var targets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24)
            };

            var selected = BountySlotManager.SelectGatheringTargetId(
                targets,
                excludedResourceIds: new HashSet<int> { 2001 },
                rng: new SequenceRandom(0, 0));

            Assert.Equal(2001, selected);
        }

        [Fact]
        public void SelectGatheringTargets_HighRarityCanRequestMultipleResourcesAcrossJobs()
        {
            var targets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(1002, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24),
                new BountyZoneItemsResolver.HarvestableItemTarget(3001, 26)
            };

            var selected = BountySlotManager.SelectGatheringTargetIds(
                targets,
                BountySlotManager.GetGatheringTargetCountForRarity(BountyRarity.Legendary),
                rng: new SequenceRandom(0, 0, 0, 0, 0, 0));

            Assert.Equal(3, selected.Count);
            Assert.Equal(3, selected.Distinct().Count());
        }

        [Fact]
        public void SelectGatheringTargets_PrefersUnusedGatherJobWhenAlternativesExist()
        {
            var targets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(1002, 2),
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24)
            };

            var selected = BountySlotManager.SelectGatheringTargetIds(
                targets,
                targetCount: 1,
                excludedJobIds: new HashSet<int> { 2 },
                rng: new SequenceRandom(0, 0));

            Assert.Equal(new[] { 2001 }, selected);
        }

        [Fact]
        public void GetGatheringTargetCountForRarity_OnlyHighRaritiesUseMultipleObjectives()
        {
            Assert.Equal(1, BountySlotManager.GetGatheringTargetCountForRarity(BountyRarity.Common));
            Assert.Equal(1, BountySlotManager.GetGatheringTargetCountForRarity(BountyRarity.Rare));
            Assert.Equal(2, BountySlotManager.GetGatheringTargetCountForRarity(BountyRarity.Epic));
            Assert.Equal(3, BountySlotManager.GetGatheringTargetCountForRarity(BountyRarity.Legendary));
        }

        [Theory]
        [InlineData(BountyRarity.Common, 30)]
        [InlineData(BountyRarity.Rare, 60)]
        [InlineData(BountyRarity.Epic, 90)]
        [InlineData(BountyRarity.Legendary, 110)]
        public void RollGatheringQuantityForRarity_UsesBountyRarityBudget(BountyRarity rarity, int expectedMinimum)
        {
            Assert.Equal(expectedMinimum, BountySlotManager.RollGatheringQuantityForRarity(rarity, new SequenceRandom(0)));
        }

        [Fact]
        public void RollGatheringQuantityForRarity_KeepsEpicAroundNinetyToOneHundredTwenty()
        {
            var quantity = BountySlotManager.RollGatheringQuantityForRarity(
                BountyRarity.Rare,
                rng: new SequenceRandom(0));

            Assert.Equal(60, quantity);

            quantity = BountySlotManager.RollGatheringQuantityForRarity(
                BountyRarity.Epic,
                rng: new SequenceRandom(30));

            Assert.Equal(120, quantity);
        }

        [Fact]
        public void RollGatheringQuantityForRarity_CapsLegendaryAtOneHundredForty()
        {
            var quantity = BountySlotManager.RollGatheringQuantityForRarity(
                BountyRarity.Legendary,
                rng: new SequenceRandom(30));

            Assert.Equal(140, quantity);
        }

        [Theory]
        [InlineData(BountyRarity.Common, 4, 8)]
        [InlineData(BountyRarity.Rare, 5, 9)]
        [InlineData(BountyRarity.Epic, 8, 13)]
        [InlineData(BountyRarity.Legendary, 10, 15)]
        public void HuntingKillRange_KeepsLongContractsUnderControl(
            BountyRarity rarity,
            int expectedMinimum,
            int expectedMaximum)
        {
            Assert.Equal(
                (expectedMinimum, expectedMaximum),
                BountySlotRecord.GetKillRangeForRarity(rarity));
        }

        [Theory]
        [InlineData(BountyRarity.Common, 2, 4)]
        [InlineData(BountyRarity.Rare, 4, 6)]
        [InlineData(BountyRarity.Epic, 8, 10)]
        [InlineData(BountyRarity.Legendary, 10, 12)]
        public void CraftingQuantity_KeepsLongContractsUnderControl(
            BountyRarity rarity,
            int expectedMinimum,
            int expectedMaximum)
        {
            Assert.Equal(
                expectedMinimum,
                BountySlotManager.RollCraftingQuantityForRarity(rarity, new SequenceRandom(0)));
            Assert.Equal(
                expectedMaximum,
                BountySlotManager.RollCraftingQuantityForRarity(
                    rarity,
                    new SequenceRandom(expectedMaximum - expectedMinimum)));
        }

        [Fact]
        public void LimitGatheringQuantityByPods_CapsContractAtThirtyPercentOfPods()
        {
            var quantity = BountySlotManager.LimitGatheringQuantityByPods(
                quantity: 200,
                maxPods: 1000,
                itemWeight: 5,
                targetCount: 1);

            Assert.Equal(60, quantity);
        }

        [Fact]
        public void LimitGatheringQuantityByPods_SharesBudgetBetweenTargets()
        {
            var quantity = BountySlotManager.LimitGatheringQuantityByPods(
                quantity: 300,
                maxPods: 1000,
                itemWeight: 2,
                targetCount: 3);

            Assert.Equal(50, quantity);
        }

        [Fact]
        public void LimitGatheringQuantityByPods_KeepsNormalQuantityWhenItFits()
        {
            var quantity = BountySlotManager.LimitGatheringQuantityByPods(
                quantity: 45,
                maxPods: 1000,
                itemWeight: 2,
                targetCount: 1);

            Assert.Equal(45, quantity);
        }

        private sealed class SequenceRandom : Random
        {
            private readonly Queue<int> _values;

            public SequenceRandom(params int[] values)
            {
                _values = new Queue<int>(values ?? Enumerable.Empty<int>());
            }

            public override int Next(int maxValue)
            {
                if (_values.Count == 0)
                    return 0;

                return _values.Dequeue() % maxValue;
            }

            public override int Next(int minValue, int maxValue)
            {
                if (maxValue <= minValue)
                    return minValue;

                return minValue + Next(maxValue - minValue);
            }

            public override double NextDouble()
            {
                return 0.5d;
            }
        }
    }
}

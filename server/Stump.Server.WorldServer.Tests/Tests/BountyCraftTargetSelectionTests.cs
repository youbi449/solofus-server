using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Stump.Server.WorldServer.Game.Bounties;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyCraftTargetSelectionTests
    {
        [Fact]
        public void SelectBestCraftTarget_JobFarBelowZone_FallsBackToBestCraftableRecipe()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1, 1, 7),
                new BountySlotManager.CraftTargetCandidate(5, 5, 7),
                new BountySlotManager.CraftTargetCandidate(7, 7, 7)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 80, rng: new Random(1));

            Assert.Equal(7, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_WeakJobInHighZone_FallsBackToBestCraftableRecipe()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1, 1, 20),
                new BountySlotManager.CraftTargetCandidate(10, 10, 20),
                new BountySlotManager.CraftTargetCandidate(18, 18, 20),
                new BountySlotManager.CraftTargetCandidate(19, 19, 20)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 100, rng: new Random(1));

            Assert.Equal(19, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_LevelOneOnly_CanStartCraftBountyProgression()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1, 1, 200)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 1, rng: new Random(1));

            Assert.Equal(1, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_RecipeAboveJobLevel_IsNotEligible()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(10, 10, 1),
                new BountySlotManager.CraftTargetCandidate(2, 2, 1)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 10, rng: new Random(1));

            Assert.Equal(0, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_ZoneBelowJob_PrefersClosestToZoneLevel()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(10, 10, 100),
                new BountySlotManager.CraftTargetCandidate(75, 75, 100),
                new BountySlotManager.CraftTargetCandidate(82, 82, 100),
                new BountySlotManager.CraftTargetCandidate(100, 100, 100)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 80, rng: new Random(1));

            Assert.Equal(82, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_LowZoneForHighJob_StillLetsZoneMatter()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(10, 10, 100),
                new BountySlotManager.CraftTargetCandidate(80, 80, 100)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 10, rng: new Random(1));

            Assert.Equal(10, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_WithoutZoneLevelCraft_DoesNotOfferRecipeAboveZoneEnvelope()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(80, 80, 120),
                new BountySlotManager.CraftTargetCandidate(120, 120, 120)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 20, rng: new Random(1));

            Assert.Equal(0, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_RejectsRecipeWithIngredientAboveZoneDifficulty()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(6925, 20, 200, 15, 46),
                new BountySlotManager.CraftTargetCandidate(2001, 20, 200, 15, 20)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 20, rng: new Random(1));

            Assert.Equal(2001, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_UsesSoftIngredientFallbackWhenStrictPoolIsEmpty()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(3001, 20, 200, 15, 45)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(candidates, zoneLevel: 20, rng: new Random(1));

            Assert.Equal(3001, selected);
        }

        [Fact]
        public void FilterCraftCandidatesForZone_WidensOnlyToFillAMultiTargetOffer()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(3001, 20, 200, 15, 20),
                new BountySlotManager.CraftTargetCandidate(3002, 20, 200, 16, 45)
            };

            var selected = BountySlotManager.FilterCraftCandidatesForZone(candidates, zoneLevel: 20, minimumCount: 2);

            Assert.Equal(2, selected.Count);
            Assert.Contains(selected, candidate => candidate.ItemId == 3001);
            Assert.Contains(selected, candidate => candidate.ItemId == 3002);
        }

        [Fact]
        public void SelectCycleCraftTargets_RejectsHighLevelPercepteurPotionForAstrub()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1183, 20, 200, 26, 26),
                new BountySlotManager.CraftTargetCandidate(14553, 195, 200, 26, 106),
                new BountySlotManager.CraftTargetCandidate(6925, 20, 200, 15, 46),
                new BountySlotManager.CraftTargetCandidate(2001, 20, 200, 15, 20)
            };

            var selected = BountySlotManager.SelectCycleCraftTargets(
                candidates,
                zoneLevel: 20,
                targetCount: 2,
                preferComplex: true,
                complexitySelector: candidate => candidate.ItemId == 14553 ? 99d : 1d);

            Assert.Equal(2, selected.Count);
            Assert.DoesNotContain(selected, candidate => candidate.ItemId == 14553);
            Assert.DoesNotContain(selected, candidate => candidate.ItemId == 6925);
            Assert.All(selected, candidate => Assert.InRange(candidate.ResultLevel, 18, 22));
        }

        [Fact]
        public void SelectBestCraftTarget_ExcludesPreviousTargetsWhenAlternativesExist()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1, 1, 30, 10),
                new BountySlotManager.CraftTargetCandidate(20, 20, 30, 10),
                new BountySlotManager.CraftTargetCandidate(30, 30, 30, 10)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(
                candidates,
                zoneLevel: 80,
                excludedItemIds: new HashSet<int> { 30 },
                rng: new Random(1));

            Assert.Equal(20, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_PrefersUnusedJobWithinPreferredBand()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(101, 30, 30, 10),
                new BountySlotManager.CraftTargetCandidate(102, 28, 30, 10),
                new BountySlotManager.CraftTargetCandidate(201, 27, 27, 20),
                new BountySlotManager.CraftTargetCandidate(202, 26, 27, 20)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(
                candidates,
                zoneLevel: 100,
                excludedJobIds: new HashSet<int> { 10 },
                rng: new Random(1));

            Assert.Equal(201, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_CanSelectAnyCraftJobWithinPreferredBand()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(101, 20, 20, 10),
                new BountySlotManager.CraftTargetCandidate(201, 20, 20, 20),
                new BountySlotManager.CraftTargetCandidate(301, 20, 20, 30)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(
                candidates,
                zoneLevel: 20,
                rng: new SequenceRandom(2));

            Assert.Equal(301, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_ExcludedCordonnier_UsesAnotherCraftJob()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(1501, 1, 30, 15),
                new BountySlotManager.CraftTargetCandidate(1502, 20, 30, 15),
                new BountySlotManager.CraftTargetCandidate(2601, 20, 30, 26),
                new BountySlotManager.CraftTargetCandidate(2801, 19, 30, 28)
            };

            var selected = BountySlotManager.SelectBestCraftTarget(
                candidates,
                zoneLevel: 30,
                excludedJobIds: new HashSet<int> { 15 },
                rng: new SequenceRandom(0));

            Assert.NotEqual(15, selected.JobId);
            Assert.NotEqual(1, selected.ResultLevel);
        }

        [Fact]
        public void SelectBestCraftTarget_CanDisableJobBalancingForBestAvailableComparison()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(101, 18, 20, 10),
                new BountySlotManager.CraftTargetCandidate(201, 20, 20, 20)
            };

            var selected = BountySlotManager.SelectBestCraftTarget(
                candidates,
                zoneLevel: 20,
                rng: new SequenceRandom(0),
                balanceJobs: false);

            Assert.Equal(201, selected.ItemId);
        }


        [Fact]
        public void SelectBestCraftTarget_SkipsUsedJobWhenNoOtherJobCanCraft()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(101, 20, 20, 10),
                new BountySlotManager.CraftTargetCandidate(102, 19, 20, 10)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(
                candidates,
                zoneLevel: 100,
                excludedJobIds: new HashSet<int> { 10 },
                rng: new Random(1));

            Assert.Equal(0, selected);
        }

        [Fact]
        public void SelectBestCraftTarget_FallsBackWhenAllCandidatesAreExcluded()
        {
            var candidates = new[]
            {
                new BountySlotManager.CraftTargetCandidate(80, 80, 80)
            };

            var selected = BountySlotManager.SelectBestCraftTargetId(
                candidates,
                zoneLevel: 80,
                excludedItemIds: new HashSet<int> { 80 },
                rng: new Random(1));

            Assert.Equal(80, selected);
        }

        [Fact]
        public void SelectLegendaryCraftMilestoneSet_UsesTheCompleteSetClosestToTheZoneLevel()
        {
            var lowerSet = new BountySlotManager.CraftMilestoneSetCandidate(
                itemSetId: 10,
                averageLevel: 40,
                targets: new[]
                {
                    new BountySlotManager.CraftTargetCandidate(101, 40, 200, 10),
                    new BountySlotManager.CraftTargetCandidate(102, 40, 200, 20)
                });
            var matchingSet = new BountySlotManager.CraftMilestoneSetCandidate(
                itemSetId: 20,
                averageLevel: 78,
                targets: new[]
                {
                    new BountySlotManager.CraftTargetCandidate(201, 75, 200, 10),
                    new BountySlotManager.CraftTargetCandidate(202, 80, 200, 20),
                    new BountySlotManager.CraftTargetCandidate(203, 79, 200, 30)
                });

            var selected = BountySlotManager.SelectLegendaryCraftMilestoneSet(
                new[] { lowerSet, matchingSet }, zoneLevel: 80, rng: new Random(1));

            Assert.Equal(20, selected.ItemSetId);
            Assert.Equal(new[] { 201, 202, 203 }, selected.Targets.Select(target => target.ItemId));
        }

        [Fact]
        public void SelectLegendaryCraftMilestoneSet_RejectsSetsFarFromTheZoneLevel()
        {
            var set = new BountySlotManager.CraftMilestoneSetCandidate(
                itemSetId: 10,
                averageLevel: 20,
                targets: new[]
                {
                    new BountySlotManager.CraftTargetCandidate(101, 20, 200, 10),
                    new BountySlotManager.CraftTargetCandidate(102, 20, 200, 20)
                });

            var selected = BountySlotManager.SelectLegendaryCraftMilestoneSet(
                new[] { set }, zoneLevel: 100, rng: new Random(1));

            Assert.Equal(0, selected.ItemSetId);
        }

        private sealed class SequenceRandom : Random
        {
            private readonly Queue<int> _values;

            public SequenceRandom(params int[] values)
            {
                _values = new Queue<int>(values ?? new int[0]);
            }

            public override int Next(int maxValue)
            {
                if (_values.Count == 0)
                    return 0;

                return _values.Dequeue() % maxValue;
            }
        }
    }
}

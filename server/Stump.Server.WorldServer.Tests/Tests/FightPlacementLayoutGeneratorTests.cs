using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Fights.Placement;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class FightPlacementLayoutGeneratorTests
    {
        [Fact]
        public void BuildTargets_ScalesTheBandsOnTheWalkableSpan()
        {
            var map = FightPlacementTestMaps.Create();

            var targets = FightPlacementLayoutGenerator.BuildTargets(map);

            Assert.Equal(new[]
            {
                FightPlacementEngagementProfile.Melee,
                FightPlacementEngagementProfile.Mid,
                FightPlacementEngagementProfile.Long,
                FightPlacementEngagementProfile.Flank,
            }, targets.Select(target => target.Profile).ToArray());

            Assert.True(targets[0].MaximumDistance < targets[1].MinimumDistance,
                "melee and mid bands must not overlap");
            Assert.True(targets[1].MaximumDistance < targets[2].MinimumDistance,
                "mid and long bands must not overlap");
            Assert.True(targets[2].MaximumDistance <= FightPlacementLayoutGenerator.MaximumGeneratedEngagementDistance);
            Assert.True(targets[2].MaximumDistance > targets[1].MaximumDistance,
                "the long band must open farther than the mid one");
            Assert.True(targets[3].MinimumLateralSeparation >= 2,
                "the flank profile must separate the camps on both map axes");
        }

        [Fact]
        public void BuildTargets_OnASmallMap_OnlyOffersWhatFits()
        {
            // Fifteen walkable cells in a line: the map cannot host a distant opening.
            var map = FightPlacementTestMaps.CreateOpenOnly(Enumerable.Range(0, 15).ToArray());

            var targets = FightPlacementLayoutGenerator.BuildTargets(map);

            Assert.All(targets, target => Assert.True(
                target.MaximumDistance <= FightPlacementLayoutGenerator.MaximumGeneratedEngagementDistance));
            Assert.DoesNotContain(targets, target => target.Profile == FightPlacementEngagementProfile.Long);
        }

        [Fact]
        public void TryGenerate_OpensEachBandAtItsOwnDistance()
        {
            var map = FightPlacementTestMaps.Create();
            var distances = new List<int>();

            foreach (var target in FightPlacementLayoutGenerator.BuildTargets(map))
            {
                var candidate = FightPlacementLayoutGenerator.TryGenerate(map, 8, new Random(100 + (int)target.Profile),
                    target, out var failure);

                Assert.True(candidate != null, string.Format("{0}: {1}", target, failure));
                Assert.Equal(8, candidate.BlueCells.Length);
                Assert.Equal(8, candidate.RedCells.Length);
                Assert.InRange(candidate.EngagementDistance, target.MinimumDistance, target.MaximumDistance);

                var certification = FightPlacementLayoutCertifier.Certify(map,
                    candidate.BlueCells.Select(cell => cell.Id), candidate.RedCells.Select(cell => cell.Id),
                    8, FightPlacementLayoutCertifier.MaximumEngagementDistance);
                Assert.True(certification.IsCertified, certification.Failure);
                Assert.Equal(candidate.EngagementDistance, certification.EngagementDistance);

                distances.Add(candidate.EngagementDistance);
            }

            // The whole point of the bands: rotations must not all reopen at the same range.
            Assert.Equal(distances.Count, distances.Distinct().Count());
            Assert.True(distances.Max() - distances.Min() >= 5,
                string.Format("ranges are too close together: {0}", string.Join(",", distances)));
        }

        [Fact]
        public void TryGenerate_KeepsTheRequestedCellsPerTeam()
        {
            var map = FightPlacementTestMaps.Create();
            var target = FightPlacementLayoutGenerator.BuildTargets(map)[1];

            var candidate = FightPlacementLayoutGenerator.TryGenerate(map, 12, new Random(7), target, out var failure);

            Assert.True(candidate != null, failure);
            Assert.Equal(12, candidate.BlueCells.Length);
            Assert.Equal(12, candidate.RedCells.Length);
        }

        [Fact]
        public void TryGenerate_FlankKeepsTheSecondCampLaterallySeparated()
        {
            var map = FightPlacementTestMaps.Create();
            var target = FightPlacementLayoutGenerator.BuildTargets(map)
                .Single(entry => entry.Profile == FightPlacementEngagementProfile.Flank);

            var candidate = FightPlacementLayoutGenerator.TryGenerate(map, 8, new Random(17), target,
                out var failure);

            Assert.True(candidate != null, failure);
            var blueAnchor = new MapPoint(candidate.BlueCells[0]);
            Assert.All(candidate.RedCells, redCell =>
            {
                var redPoint = new MapPoint(redCell);
                Assert.True(Math.Abs(blueAnchor.X - redPoint.X) >= target.MinimumLateralSeparation);
                Assert.True(Math.Abs(blueAnchor.Y - redPoint.Y) >= target.MinimumLateralSeparation);
            });
        }

        [Fact]
        public void TryGenerate_OnAMapWithoutEnoughRoom_Fails()
        {
            var map = FightPlacementTestMaps.CreateOpenOnly(Enumerable.Range(0, 15).ToArray());
            var targets = FightPlacementLayoutGenerator.BuildTargets(map);

            var candidate = FightPlacementLayoutGenerator.TryGenerate(map, 8, new Random(1), targets[0], out var failure);

            Assert.Null(candidate);
            Assert.Contains("walkable cells", failure);
        }

        [Fact]
        public void TryGenerate_NeverReturnsALayoutTheCertifierRejects()
        {
            // Walls force the blob search to work around obstacles, which is where an
            // unverified generator would start handing out unreachable start cells.
            var walls = Enumerable.Range(0, 560).Where(id => id % 7 == 0 && id % 3 != 0).ToArray();
            var map = FightPlacementTestMaps.Create(walls);
            var generatedCount = 0;

            foreach (var target in FightPlacementLayoutGenerator.BuildTargets(map))
            {
                for (var seed = 0; seed < 25; seed++)
                {
                    var candidate = FightPlacementLayoutGenerator.TryGenerate(map, 8, new Random(seed), target, out _);
                    if (candidate == null)
                        continue;

                    generatedCount++;

                    var certification = FightPlacementLayoutCertifier.Certify(map,
                        candidate.BlueCells.Select(cell => cell.Id), candidate.RedCells.Select(cell => cell.Id),
                        8, FightPlacementLayoutCertifier.MaximumEngagementDistance);

                    Assert.True(certification.IsCertified, string.Format("{0} seed {1} produced a rejected layout: {2}",
                        target, seed, certification.Failure));
                    Assert.InRange(certification.EngagementDistance, target.MinimumDistance, target.MaximumDistance);
                    Assert.Equal(8, candidate.BlueCells.Length);
                    Assert.Equal(8, candidate.RedCells.Length);
                }
            }

            Assert.True(generatedCount > 0, "the walled map never produced a layout, so nothing was checked");
        }
    }
}

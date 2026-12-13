using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerSightlineAdvisorTests
    {
        [Fact]
        public void Sightline_VerticalLine_OnlyCellsOnTheSegmentBlock()
        {
            var from = new MapPoint(10, 5);
            var to = new MapPoint(10, 10);

            Assert.True(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(10, 7).CellId));
            Assert.False(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(11, 7).CellId));
        }

        [Fact]
        public void Sightline_HorizontalLine_OnlyCellsOnTheSegmentBlock()
        {
            var from = new MapPoint(8, 5);
            var to = new MapPoint(13, 5);

            Assert.True(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(11, 5).CellId));
            Assert.False(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(11, 6).CellId));
        }

        [Fact]
        public void Sightline_DiagonalLine_OnlyCellsOnTheSegmentBlock()
        {
            var from = new MapPoint(6, 3);
            var to = new MapPoint(11, 8);

            Assert.True(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(8, 5).CellId));
            Assert.False(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(8, 6).CellId));
        }

        [Fact]
        public void Sightline_EndpointCellsAreReportedAsBlocking()
        {
            var from = new MapPoint(8, 5);
            var to = new MapPoint(13, 5);

            Assert.True(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(8, 5).CellId));
            Assert.True(AdventurerSightlineAdvisor.IsCellOnSightline(from, to, new MapPoint(13, 5).CellId));
        }

        [Fact]
        public void Sightline_FromEqualsTo_DoesNotBlockAnything()
        {
            var from = new MapPoint(10, 5);

            Assert.False(AdventurerSightlineAdvisor.IsCellOnSightline(from, from, new MapPoint(10, 5).CellId));
        }

        [Fact]
        public void PlacementScore_AllyWithoutUsefulActionDoesNotCreateSightlinePenalty()
        {
            var opportunity = new AdventurerSightlineOpportunity(
                new MapPoint(10, 5),
                new MapPoint(10, 10),
                hasUsefulAction: false,
                openWithCasterPresent: true,
                openWithoutCaster: true);

            var evaluation = AdventurerSightlineAdvisor.EvaluatePlacement(
                new[] { opportunity },
                new MapPoint(10, 7).CellId,
                AdventurerSightlinePlacementKind.PlacedActor);

            Assert.Equal(0, evaluation.UsefulSightlines);
            Assert.Equal(0, evaluation.BlockedSightlines);
            Assert.Equal(0d, evaluation.Score);
        }

        [Fact]
        public void PlacedActor_KeepsCasterAsPotentialSightlineBlocker()
        {
            var opportunity = new AdventurerSightlineOpportunity(
                new MapPoint(10, 5),
                new MapPoint(10, 10),
                hasUsefulAction: true,
                openWithCasterPresent: false,
                openWithoutCaster: true);
            var candidate = new MapPoint(10, 7).CellId;

            var summon = AdventurerSightlineAdvisor.EvaluatePlacement(
                new[] { opportunity },
                candidate,
                AdventurerSightlinePlacementKind.PlacedActor);
            var movement = AdventurerSightlineAdvisor.EvaluatePlacement(
                new[] { opportunity },
                candidate,
                AdventurerSightlinePlacementKind.MovingFighter);

            Assert.Equal(0, summon.UsefulSightlines);
            Assert.Equal(0, summon.BlockedSightlines);
            Assert.Equal(1, movement.UsefulSightlines);
            Assert.Equal(1, movement.BlockedSightlines);
            Assert.True(movement.Score < 0d);
        }

        [Fact]
        public void SightlinePenalty_CannotRemoveOtherwiseUsefulPlacement()
        {
            Assert.Equal(1d, AdventurerPlanner.ApplySecondarySightlineScore(10d, -200d));
            Assert.Equal(0d, AdventurerPlanner.ApplySecondarySightlineScore(0d, 24d));
        }

        [Fact]
        public void CountBlockedAllySightlines_WithoutFightReturnsZero()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Enutrof, AdventurerElement.Earth);

            Assert.Equal(0, AdventurerSightlineAdvisor.CountBlockedAllySightlines(ctx, new Cell(9) { Id = 120 }));
        }

        [Fact]
        public void CountBlockedAllySightlines_NullCandidateReturnsZero()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Osamodas, AdventurerElement.Neutral);

            Assert.Equal(0, AdventurerSightlineAdvisor.CountBlockedAllySightlines(ctx, null));
        }
    }
}

using Stump.Server.WorldServer.Game.Fights.Placement;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class FightPlacementLayoutRotationTests
    {
        [Fact]
        public void CurrentLayout_IsNotRepeatedAfterItsFight()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[] { 10, 20, 30, 40 }, 20, 1, null);

            Assert.DoesNotContain(20, eligible);
            Assert.Equal(new[] { 10, 30, 40 }, eligible);
        }

        [Fact]
        public void LayoutAfterTwoFights_CannotRepeatThePreviousLayout()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[] { 10, 20, 30, 40 }, 20, 2, null);

            Assert.DoesNotContain(20, eligible);
            Assert.Equal(new[] { 10, 30, 40 }, eligible);
        }

        [Fact]
        public void PinnedLayout_WinsOverTheNormalRotation()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[] { 10, 20, 30, 40 }, 20, 2, 30);

            Assert.Equal(new[] { 30 }, eligible);
        }

        [Fact]
        public void SingleActiveLayout_RemainsAvailableAfterTwoFights()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[] { 20 }, 20, 2, null);

            Assert.Equal(new[] { 20 }, eligible);
        }

        [Fact]
        public void UnusedCurrentLayout_IsKeptForItsFirstFight()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[] { 10, 20, 30 }, 20, 0, null);

            Assert.Equal(new[] { 20 }, eligible);
        }

        [Fact]
        public void CurrentProfile_IsNotRepeatedWhenAnotherProfileExists()
        {
            var eligible = FightPlacementLayoutRotation.GetEligibleLayoutIds(
                new[]
                {
                    new FightPlacementLayoutRotationCandidate(10, "generated:melee"),
                    new FightPlacementLayoutRotationCandidate(20, "generated:mid"),
                    new FightPlacementLayoutRotationCandidate(30, "generated:mid"),
                    new FightPlacementLayoutRotationCandidate(40, "generated:long"),
                }, 20, 1, null);

            Assert.Equal(new[] { 10, 40 }, eligible);
        }
    }
}

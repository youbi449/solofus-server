using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class TargetCriterion273Tests
    {
        [Fact]
        public void ParseCriterion_QAndLowerQ_AreSummonCapacityConditions()
        {
            var available = Assert.IsType<SummonCapacityCriterion>(TargetCriterion.ParseCriterion("*q"));
            var full = Assert.IsType<SummonCapacityCriterion>(TargetCriterion.ParseCriterion("*Q"));

            Assert.True(available.Caster);
            Assert.True(available.RequiresFreeSlot);
            Assert.True(full.Caster);
            Assert.False(full.RequiresFreeSlot);
        }

        [Theory]
        [InlineData(0, 1, true, true)]
        [InlineData(1, 1, true, false)]
        [InlineData(1, 1, false, true)]
        [InlineData(2, 1, false, true)]
        public void SummonCapacityCriterion_MatchesClient273Boundary(
            int currentSummons,
            int summonLimit,
            bool requiresFreeSlot,
            bool expected)
        {
            Assert.Equal(expected, SummonCapacityCriterion.Matches(currentSummons, summonLimit, requiresFreeSlot));
        }

        [Fact]
        public void ParseCriterion_LowerU_IsExplicitClientIgnoredToken()
        {
            var ignored = Assert.IsType<ClientIgnoredCriterion>(TargetCriterion.ParseCriterion("u"));
            Assert.Equal('u', ignored.Token);
        }
    }
}

using Stump.Server.WorldServer.Game.Exchanges.Craft.Runes;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class RuneDecraftCoefficientCalculatorTests
    {
        [Theory]
        [InlineData(0, 3.0)]
        [InlineData(4, 3.0)]
        [InlineData(5, 2.55)]
        [InlineData(10, 2.10)]
        [InlineData(20, 1.65)]
        public void Calculate_AppliesProgressiveSameItemPenalty(int recentSameItemCount, double expected)
        {
            var coefficient = RuneDecraftCoefficientCalculator.Calculate(
                isCraftable: true,
                recentSameItemCount: recentSameItemCount,
                recentDistinctItemsInBand: 1,
                craftedBaseCoefficient: 3.0,
                droppedBaseCoefficient: 0.75,
                minimumRepetitionMultiplier: 0.55);

            Assert.Equal(expected, coefficient, 2);
        }

        [Theory]
        [InlineData(3, 3.3)]
        [InlineData(5, 3.6)]
        public void Calculate_RewardsRecentDiversityInSameBand(int recentDistinctItemsInBand, double expected)
        {
            var coefficient = RuneDecraftCoefficientCalculator.Calculate(
                isCraftable: true,
                recentSameItemCount: 0,
                recentDistinctItemsInBand: recentDistinctItemsInBand,
                craftedBaseCoefficient: 3.0,
                droppedBaseCoefficient: 0.75,
                minimumRepetitionMultiplier: 0.55);

            Assert.Equal(expected, coefficient, 2);
        }

        [Fact]
        public void Calculate_UsesDroppedBaseCoefficientForNonCraftableItems()
        {
            var coefficient = RuneDecraftCoefficientCalculator.Calculate(
                isCraftable: false,
                recentSameItemCount: 0,
                recentDistinctItemsInBand: 1,
                craftedBaseCoefficient: 3.0,
                droppedBaseCoefficient: 0.75,
                minimumRepetitionMultiplier: 0.55);

            Assert.Equal(0.75, coefficient, 2);
        }
    }
}

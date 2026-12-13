using System;
using Stump.Server.WorldServer.Game.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class AdventurerCostCalculatorTests : IDisposable
    {
        public void Dispose()
        {
            AdventurerCostCalculator.ResetClockForTests();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void CalculateHiringCost_IsFreeForEveryUnlockedStarterSlotThroughLevel20(int slotNumber)
        {
            var cost = AdventurerCostCalculator.CalculateHiringCost(20, 7, slotNumber);

            Assert.Equal(0UL, cost);
        }

        [Fact]
        public void CalculateHiringCost_StartsAtFivePercentAfterStarterLevels()
        {
            var cost = AdventurerCostCalculator.CalculateHiringCost(21, 7, 2);

            Assert.Equal(219UL, cost);
        }

        [Theory]
        [InlineData(25, 1094)]
        [InlineData(30, 2188)]
        [InlineData(40, 4375)]
        [InlineData(80, 4375)]
        public void CalculateHiringCost_ReachesFullPriceAtLevelForty(int characterLevel, ulong expected)
        {
            var cost = AdventurerCostCalculator.CalculateHiringCost(characterLevel, 7, 2);

            Assert.Equal(expected, cost);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(4, true)]
        [InlineData(7, true)]
        [InlineData(8, false)]
        public void IsStarterFreeHiring_AppliesToEveryValidSlotOnly(int slotNumber, bool expected)
        {
            Assert.Equal(expected, AdventurerCostCalculator.IsStarterFreeHiring(20, slotNumber));
        }

        [Fact]
        public void GetFreeHiringMessage_ExplainsThatTheAdventurerIsFree()
        {
            Assert.Equal("Cet aventurier vous est offert gratuitement.",
                AdventurerCostCalculator.GetFreeHiringMessage());
        }

        [Fact]
        public void CalculateHiringCost_IsFreeDuringPostRebootWindow()
        {
            var start = new DateTime(2026, 8, 10, 8, 0, 0, DateTimeKind.Utc);
            AdventurerCostCalculator.ConfigureClockForTests(start, () => start.AddMinutes(10));

            Assert.True(AdventurerCostCalculator.IsPostRebootFreeHiring());
            Assert.Equal(0UL, AdventurerCostCalculator.CalculateHiringCost(80, 80, 2));
        }

        [Fact]
        public void CalculateHiringCost_UsesNormalPriceAfterPostRebootWindow()
        {
            var start = new DateTime(2026, 8, 10, 8, 0, 0, DateTimeKind.Utc);
            AdventurerCostCalculator.ConfigureClockForTests(start, () => start.AddMinutes(AdventurerCostCalculator.PostRebootFreeMinutes));

            Assert.False(AdventurerCostCalculator.IsPostRebootFreeHiring());
            Assert.Equal(4375UL, AdventurerCostCalculator.CalculateHiringCost(80, 7, 2));
        }

        [Fact]
        public void IsPostRebootFreeHiring_IsFalseWithoutRunningServerOrTestClock()
        {
            AdventurerCostCalculator.ResetClockForTests();

            Assert.False(AdventurerCostCalculator.IsPostRebootFreeHiring());
        }
    }
}

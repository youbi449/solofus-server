using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class EnutrofSummonAdvisorTests
    {
        [Fact]
        public void LowLife_PrioritizesRegeneratingChest()
        {
            Assert.Equal(13354, EnutrofSummonAdvisor.GetSummonPriority(true, false)[0]);
        }

        [Fact]
        public void CloseThreat_PrioritizesLivingBag()
        {
            Assert.Equal(13328, EnutrofSummonAdvisor.GetSummonPriority(false, true)[0]);
        }

        [Fact]
        public void SafeRange_PrioritizesLivingShovel()
        {
            Assert.Equal(13344, EnutrofSummonAdvisor.GetSummonPriority(false, false)[0]);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, true, false)]
        [InlineData(true, false, true)]
        public void SummonSearch_RequiresAFreeSlotAndNoOwnedCoreSummon(
            bool canSummon,
            bool hasOwnedCoreSummon,
            bool expected)
        {
            Assert.Equal(
                expected,
                EnutrofSummonAdvisor.ShouldSearchForSummon(canSummon, hasOwnedCoreSummon));
        }
    }
}

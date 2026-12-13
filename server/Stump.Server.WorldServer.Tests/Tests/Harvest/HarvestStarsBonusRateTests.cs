using Stump.Server.WorldServer.Game.Interactives.Skills;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Harvest
{
    public sealed class HarvestStarsBonusRateTests
    {
        [Fact]
        public void EffectiveRate_IgnoresAFasterConfiguredValue()
        {
            var previous = SkillHarvest.StarsBonusRate;
            try
            {
                SkillHarvest.StarsBonusRate = 30;
                Assert.Equal(SkillHarvest.MinimumStarsBonusRate, SkillHarvest.EffectiveStarsBonusRate);
            }
            finally
            {
                SkillHarvest.StarsBonusRate = previous;
            }
        }

        [Fact]
        public void EffectiveRate_KeepsASlowerConfiguredValue()
        {
            var previous = SkillHarvest.StarsBonusRate;
            try
            {
                SkillHarvest.StarsBonusRate = 60480;
                Assert.Equal(60480, SkillHarvest.EffectiveStarsBonusRate);
            }
            finally
            {
                SkillHarvest.StarsBonusRate = previous;
            }
        }
    }
}

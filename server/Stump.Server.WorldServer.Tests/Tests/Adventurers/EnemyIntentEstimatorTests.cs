using System;
using System.Reflection;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// EnemyIntentEstimator contract tests: the estimator must produce an
    /// empty profile for empty boards and never throw on uninitialized test
    /// actors, so the movement policy can query it unconditionally.
    /// </summary>
    public sealed class EnemyIntentEstimatorTests
    {
        [Fact]
        public void EstimateThreatReturnsEmptyProfileOnTestContext()
        {
            var ctx = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Feca,
                AdventurerElement.Water);

            var profile = EnemyIntentEstimator.EstimateThreat(ctx, null);

            Assert.NotNull(profile);
            Assert.Equal(0, profile.TotalDamage);
            Assert.Equal(0, profile.ThreateningEnemyCount);
            Assert.False(profile.AnyMeleeThreat);
            Assert.Same(EnemyIntentEstimator.ThreatProfile.Empty, profile);
        }

        [Fact]
        public void EstimateThreatAtCellReturnsEmptyProfileWithoutCell()
        {
            var ctx = AdventurerContext.CreateTest(
                Stump.DofusProtocol.Enums.PlayableBreedEnum.Feca,
                AdventurerElement.Water);

            var profile = EnemyIntentEstimator.EstimateThreatAtCell(ctx, null, null);

            Assert.Same(EnemyIntentEstimator.ThreatProfile.Empty, profile);
        }

        [Fact]
        public void ThreatProfileEmptyIsSharedAndSafe()
        {
            Assert.NotNull(EnemyIntentEstimator.ThreatProfile.Empty);
            Assert.Equal(0, EnemyIntentEstimator.ThreatProfile.Empty.TotalDamage);
            Assert.Equal(0, EnemyIntentEstimator.ThreatProfile.Empty.MaxSingleHit);
        }
    }
}

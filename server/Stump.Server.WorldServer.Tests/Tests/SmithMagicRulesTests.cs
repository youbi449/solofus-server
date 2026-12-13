using Stump.Server.WorldServer.Database.Effects;
using Stump.Server.WorldServer.Game.Exchanges.Craft.Runes;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class SmithMagicRulesTests
    {
        [Fact]
        public void OnePercentChanceOnlyAcceptsRollOne()
        {
            var chances = new SmithMagicChances(1, 0, 99);

            Assert.Equal(SmithMagicOutcome.CriticalSuccess, SmithMagicRules.ResolveOutcome(1, chances));
            Assert.Equal(SmithMagicOutcome.CriticalFailure, SmithMagicRules.ResolveOutcome(2, chances));
        }

        [Fact]
        public void DisplayedChanceRangesMatchTheOneToOneHundredRoll()
        {
            var chances = new SmithMagicChances(65, 25, 10);

            Assert.Equal(SmithMagicOutcome.CriticalSuccess, SmithMagicRules.ResolveOutcome(65, chances));
            Assert.Equal(SmithMagicOutcome.NeutralSuccess, SmithMagicRules.ResolveOutcome(66, chances));
            Assert.Equal(SmithMagicOutcome.NeutralSuccess, SmithMagicRules.ResolveOutcome(90, chances));
            Assert.Equal(SmithMagicOutcome.CriticalFailure, SmithMagicRules.ResolveOutcome(91, chances));
        }

        [Fact]
        public void HeavyExoticRuneOnlyHasOnePercentCriticalSuccess()
        {
            var calculated = new SmithMagicChances(42, 38, 20);

            var chances = SmithMagicRules.ApplyHeavyExoticRule(true, 21, calculated);

            Assert.Equal(1, chances.CriticalSuccess);
            Assert.Equal(0, chances.NeutralSuccess);
            Assert.Equal(99, chances.CriticalFailure);
        }

        [Fact]
        public void RuneAtTwentyPowerKeepsCalculatedChances()
        {
            var calculated = new SmithMagicChances(42, 38, 20);

            var chances = SmithMagicRules.ApplyHeavyExoticRule(true, 20, calculated);

            Assert.Same(calculated, chances);
        }

        [Fact]
        public void DisplayedIntegerChancesUseTheExactSameRollBoundaries()
        {
            var chances = SmithMagicRules.NormalizeForPercentRoll(
                new SmithMagicChances(34.6, 25.8, 39.6));

            Assert.Equal(34, chances.CriticalSuccess);
            Assert.Equal(26, chances.NeutralSuccess);
            Assert.Equal(40, chances.CriticalFailure);
            Assert.Equal(SmithMagicOutcome.CriticalSuccess, SmithMagicRules.ResolveOutcome(34, chances));
            Assert.Equal(SmithMagicOutcome.NeutralSuccess, SmithMagicRules.ResolveOutcome(35, chances));
            Assert.Equal(SmithMagicOutcome.CriticalFailure, SmithMagicRules.ResolveOutcome(61, chances));
        }

        [Fact]
        public void OverAndExoticPowerMayReachButNotExceedOneHundredAndOne()
        {
            Assert.True(SmithMagicRules.CanAddNaturalRune(50, 50, 101));
            Assert.False(SmithMagicRules.CanAddNaturalRune(50, 50, 102));
            Assert.True(SmithMagicRules.CanAddNaturalRune(40, 50, 20));
            Assert.True(SmithMagicRules.CanAddExoticPower(91, 10));
            Assert.False(SmithMagicRules.CanAddExoticPower(91, 11));
        }

        [Theory]
        [InlineData(false, false, true)]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        public void TranscendenceRequiresAnUnlockedItemWithoutOverOrExotic(
            bool hasOverOrExotic,
            bool isLocked,
            bool expected)
        {
            Assert.Equal(expected, SmithMagicRules.CanApplyTranscendence(hasOverOrExotic, isLocked));
        }

        [Fact]
        public void OverVitalityBoostDoesNotThrowWhenEffectTemplateIsMissing()
        {
            var boosted = SmithMagicRules.ApplyRuneBoostDelta(80, 10, null, false);

            Assert.Equal(90, boosted);
        }

        [Fact]
        public void PositiveVitalityBoostAddsTheRuneValue()
        {
            var template = new EffectTemplate { BonusType = 1 };

            var boosted = SmithMagicRules.ApplyRuneBoostDelta(80, 10, template, false);

            Assert.Equal(90, boosted);
        }

        [Fact]
        public void MalusBoostSubtractsTheRuneValue()
        {
            var template = new EffectTemplate { BonusType = -1 };

            var boosted = SmithMagicRules.ApplyRuneBoostDelta(20, 10, template, false);

            Assert.Equal(10, boosted);
        }

        [Theory]
        [InlineData(0, false, false, 0)]
        [InlineData(0, false, true, 1)]
        [InlineData(1, false, true, 2)]
        [InlineData(2, false, true, 3)]
        [InlineData(3, false, true, 3)]
        [InlineData(2, true, true, 0)]
        [InlineData(3, true, true, 0)]
        [InlineData(0, true, true, 0)]
        public void LossRiskLevelReflectsTheDeBoostEffectPriority(
            byte flag,
            bool isTargetLine,
            bool lossPossible,
            byte expected)
        {
            Assert.Equal(expected, SmithMagicRules.ComputeLossRiskLevel(flag, isTargetLine, lossPossible));
        }

        [Fact]
        public void LossRiskLevelIsAlwaysSafeWhenNoLossIsPossible()
        {
            Assert.Equal(0, SmithMagicRules.ComputeLossRiskLevel(3, false, false));
            Assert.Equal(0, SmithMagicRules.ComputeLossRiskLevel(2, false, false));
            Assert.Equal(0, SmithMagicRules.ComputeLossRiskLevel(0, false, false));
        }
    }
}

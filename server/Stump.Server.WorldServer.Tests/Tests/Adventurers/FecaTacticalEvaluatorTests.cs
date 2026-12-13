using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class FecaTacticalEvaluatorTests
    {
        [Fact]
        public void AcceptedProtectionSummon_SurvivesTheGenericSummonPressureGate()
        {
            var candidate = new AdventurerCandidate
            {
                IsSummon = true
            };
            var evaluation = FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.ProtectionSummon,
                HasCastCell = true,
                IsCastCellFree = true,
                HasSummonSlot = true,
                ProtectionPayoffScore = 42d
            });

            var rejected = FecaAdventurerPolicy.TryRejectProtectionSummonCandidate(
                candidate,
                evaluation,
                out var rejectionReason);
            var genericPayoff = AdventurerUtilityPayoffEvaluator.Instance.Evaluate(null, null, candidate);

            Assert.False(rejected);
            Assert.Null(rejectionReason);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(42d, candidate.MechanicPayoffScore);
            Assert.Equal("protection summon has valid cell and payoff", candidate.MechanicPayoffReason);
            Assert.True(genericPayoff.Allowed);
            Assert.Equal("protection summon has valid cell and payoff", genericPayoff.Reason);
        }

        [Fact]
        public void ProtectionSummon_IsAcceptedWithoutActorTarget_WhenCellSlotAndPayoffAreValid()
        {
            var evaluation = FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.ProtectionSummon,
                HasActorTarget = false,
                HasCastCell = true,
                IsCastCellFree = true,
                HasSummonSlot = true,
                ProtectionPayoffScore = 37.5d
            });

            Assert.True(evaluation.Accepted);
            Assert.Equal("protection summon has valid cell and payoff", evaluation.Reason);
            Assert.Equal(37.5d, evaluation.Score);
        }

        [Theory]
        [InlineData(false, true, 42d, "protection summon cell is not free")]
        [InlineData(true, false, 42d, "protection summon slot unavailable")]
        [InlineData(true, true, 0d, "protection summon has no payoff")]
        public void RejectedProtectionSummon_DoesNotMarkMechanicPayoff(
            bool isCastCellFree,
            bool hasSummonSlot,
            double protectionPayoffScore,
            string expectedReason)
        {
            var candidate = new AdventurerCandidate
            {
                IsSummon = true
            };
            var evaluation = FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.ProtectionSummon,
                HasCastCell = true,
                IsCastCellFree = isCastCellFree,
                HasSummonSlot = hasSummonSlot,
                ProtectionPayoffScore = protectionPayoffScore
            });
            var rejected = FecaAdventurerPolicy.TryRejectProtectionSummonCandidate(
                candidate,
                evaluation,
                out var rejectionReason);

            Assert.True(rejected);
            Assert.False(evaluation.Accepted);
            Assert.Equal(expectedReason, evaluation.Reason);
            Assert.Equal(expectedReason, rejectionReason);
            Assert.False(candidate.MechanicPayoffEvaluated);
            Assert.Equal(0d, candidate.MechanicPayoffScore);
            Assert.Null(candidate.MechanicPayoffReason);
        }

        [Fact]
        public void DirectArmor_IsRejectedWithoutAThreatenedActorTarget()
        {
            var evaluation = FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.DirectArmor,
                HasActorTarget = true,
                IsActorTargetThreatened = false
            });

            Assert.False(evaluation.Accepted);
            Assert.Equal("direct armor needs threatened actor target", evaluation.Reason);
        }
    }
}

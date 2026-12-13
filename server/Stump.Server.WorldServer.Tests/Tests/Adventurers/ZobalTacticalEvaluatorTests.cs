using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.DofusProtocol.Enums;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class ZobalTacticalEvaluatorTests
    {
        [Fact]
        public void TranseNeverTargetsTheCaster()
        {
            var evaluation = ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Transe,
                    HasActorTarget = true,
                    TargetIsCaster = true,
                    TargetIsAlly = true,
                    TargetThreatened = true
                });

            Assert.False(evaluation.Accepted);
            Assert.Equal("transe cannot target the caster", evaluation.Reason);
        }

        [Fact]
        public void TranseRejectsAProtectionThatLeavesTheCasterInDanger()
        {
            var evaluation = ZobalTacticalEvaluator.Evaluate(
                ValidTranseIntent(casterLifeCostDangerous: true));

            Assert.False(evaluation.Accepted);
            Assert.Equal(
                "transe life cost leaves the caster in danger",
                evaluation.Reason);
        }

        [Fact]
        public void TranseRequiresAThreatenedAllyAndNoCastableAlternative()
        {
            var noTarget = ValidTranseIntent();
            noTarget.HasActorTarget = false;
            var enemyTarget = ValidTranseIntent();
            enemyTarget.TargetIsAlly = false;
            var safeTarget = ValidTranseIntent();
            safeTarget.TargetThreatened = false;
            var alternative = ValidTranseIntent();
            alternative.HasActuallyCastableAlternative = true;

            Assert.Equal(
                "transe needs a threatened allied target",
                ZobalTacticalEvaluator.Evaluate(noTarget).Reason);
            Assert.Equal(
                "transe needs a threatened allied target",
                ZobalTacticalEvaluator.Evaluate(enemyTarget).Reason);
            Assert.Equal(
                "transe needs a threatened allied target",
                ZobalTacticalEvaluator.Evaluate(safeTarget).Reason);
            Assert.Equal(
                "transe has an actually castable safer shield",
                ZobalTacticalEvaluator.Evaluate(alternative).Reason);
            Assert.True(ZobalTacticalEvaluator.Evaluate(ValidTranseIntent()).Accepted);
        }

        [Fact]
        public void DiffractionRequiresNetAllyValueAboveTheBestSimpleAction()
        {
            var stronger = ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Diffraction,
                    AlliedProtectionValue = 900d,
                    EnemyProtectionValue = 300d,
                    BestSimpleActionValue = 500d
                });
            var tied = ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Diffraction,
                    AlliedProtectionValue = 800d,
                    EnemyProtectionValue = 300d,
                    BestSimpleActionValue = 500d
                });

            Assert.True(stronger.Accepted);
            Assert.Equal(600d, stronger.NetProtectionValue);
            Assert.Equal(100d, stronger.Advantage);
            Assert.False(tied.Accepted);
            Assert.Equal(
                "diffraction net protection does not beat the best simple action",
                tied.Reason);
        }

        [Fact]
        public void TranseLifeCostUsesTheRealVitalityPercentageAndNearbyThreat()
        {
            Assert.True(ZobalTacticalEvaluator.IsTranseLifeCostDangerous(
                casterLife: 1139,
                casterMaxLife: 4603,
                vitalityCostPercent: 70,
                nearbyEnemyCount: 0));
            Assert.False(ZobalTacticalEvaluator.IsTranseLifeCostDangerous(
                casterLife: 4603,
                casterMaxLife: 4603,
                vitalityCostPercent: 70,
                nearbyEnemyCount: 0));
            Assert.True(ZobalTacticalEvaluator.IsTranseLifeCostDangerous(
                casterLife: 4603,
                casterMaxLife: 4603,
                vitalityCostPercent: 70,
                nearbyEnemyCount: 1));
        }

        [Fact]
        public void AcceptedProtectionCarriesItsProofToTheCommonCandidate()
        {
            var evaluation = ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Diffraction,
                    AlliedProtectionValue = 900d,
                    EnemyProtectionValue = 300d,
                    BestSimpleActionValue = 500d
                });
            var candidate = new AdventurerCandidate { SpellId = 13385 };

            ZobalProtectionCandidateAdapter.Apply(candidate, evaluation);

            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(600d, candidate.MechanicPayoffScore);
            Assert.Equal(evaluation.Reason, candidate.MechanicPayoffReason);
        }

        private static ZobalProtectionIntent ValidTranseIntent(
            bool casterLifeCostDangerous = false)
        {
            return new ZobalProtectionIntent
            {
                Kind = ZobalProtectionKind.Transe,
                HasActorTarget = true,
                TargetIsAlly = true,
                TargetThreatened = true,
                CasterLifeCostDangerous = casterLifeCostDangerous,
                AlliedProtectionValue = 450d
            };
        }
    }
}

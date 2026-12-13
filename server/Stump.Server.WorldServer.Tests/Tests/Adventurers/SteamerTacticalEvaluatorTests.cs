using System.Collections.Generic;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SteamerTacticalEvaluatorTests
    {
        [Fact]
        public void SimpleLethalWinsOtherwiseBestConcreteTurretPayoffWins()
        {
            var options = new List<SteamerTacticalOption>
            {
                Turret(SteamerTacticalActionKind.SummonHarpooner, 3212, 110d),
                Turret(SteamerTacticalActionKind.SummonGuardian, 3213, 175d),
                Turret(SteamerTacticalActionKind.SummonTactirelle, 3214, 25d)
            };

            var lethal = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
            {
                TargetLife = 90,
                BestSimpleDamage = 90d,
                BestSimpleValue = 90d,
                Options = options
            });

            Assert.False(lethal.UseMechanic);
            Assert.Equal(SteamerTacticalActionKind.SimpleDamage, lethal.Kind);
            Assert.Equal("simple lethal damage wins", lethal.Reason);

            var nonLethal = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
            {
                TargetLife = 300,
                BestSimpleDamage = 80d,
                BestSimpleValue = 80d,
                Options = options
            });

            Assert.True(nonLethal.UseMechanic);
            Assert.Equal(SteamerTacticalActionKind.SummonGuardian, nonLethal.Kind);
            Assert.Equal(3213, nonLethal.SpellId);
            Assert.Equal(95d, nonLethal.Advantage);
            Assert.Equal(175d, nonLethal.ProjectedValue);
        }

        [Fact]
        public void PlacementNeedsARealEffectAndMustNotBlockAnAlly()
        {
            var blockingHarpooner = SteamerTacticalEvaluator.BuildPlacementOption(
                SteamerTacticalActionKind.SummonHarpooner,
                3212,
                140,
                new SteamerPlacementSnapshot
                {
                    IsLegal = true,
                    BlocksAllyPath = true,
                    EffectiveDamage = 250d
                });
            var noEffectGuardian = SteamerTacticalEvaluator.BuildPlacementOption(
                SteamerTacticalActionKind.SummonGuardian,
                3213,
                141,
                new SteamerPlacementSnapshot
                {
                    IsLegal = true
                });
            var usefulTactirelle = SteamerTacticalEvaluator.BuildPlacementOption(
                SteamerTacticalActionKind.SummonTactirelle,
                3214,
                142,
                new SteamerPlacementSnapshot
                {
                    IsLegal = true,
                    SafeDisplacementGain = 30d
                });

            var evaluation = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
            {
                TargetLife = 500,
                BestSimpleDamage = 10d,
                BestSimpleValue = 10d,
                Options = new[] { blockingHarpooner, noEffectGuardian, usefulTactirelle }
            });

            Assert.False(blockingHarpooner.IsNonBlocking);
            Assert.False(noEffectGuardian.HasRealEffect);
            Assert.True(usefulTactirelle.IsNonBlocking);
            Assert.True(usefulTactirelle.HasRealEffect);
            Assert.True(evaluation.UseMechanic);
            Assert.Equal(SteamerTacticalActionKind.SummonTactirelle, evaluation.Kind);
            Assert.Equal((short)142, evaluation.CastCellId);
            Assert.Equal(20d, evaluation.Advantage);
        }

        [Fact]
        public void EvolutionNeedsTheFullWinningSequenceAndIntentExpiresWhenStateChanges()
        {
            var incomplete = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
            {
                AvailableAp = 7,
                TargetLife = 500,
                BestSimpleDamage = 100d,
                BestSimpleValue = 100d,
                BoardSignature = "target=10;harpooner=44:e2",
                Options = new[]
                {
                    new SteamerTacticalOption
                    {
                        Kind = SteamerTacticalActionKind.Evolution,
                        SpellId = 3215,
                        TurretId = 44,
                        ApCost = 2,
                        IsLegal = true,
                        HasRealEffect = true,
                        IsNonBlocking = true,
                        FollowUpValue = 220d
                    }
                }
            });

            Assert.False(incomplete.UseMechanic);

            var complete = SteamerTacticalEvaluator.Evaluate(new SteamerTacticalSnapshot
            {
                AvailableAp = 7,
                TargetId = 10,
                TargetLife = 500,
                BestSimpleDamage = 100d,
                BestSimpleValue = 100d,
                BoardSignature = "target=10;harpooner=44:e2",
                Options = new[]
                {
                    new SteamerTacticalOption
                    {
                        Kind = SteamerTacticalActionKind.Evolution,
                        SpellId = 3215,
                        TurretId = 44,
                        ApCost = 2,
                        FollowUpSpellId = 3218,
                        FollowUpApCost = 5,
                        IsLegal = true,
                        HasRealEffect = true,
                        IsNonBlocking = true,
                        FollowUpValue = 220d,
                        StateSignature = "harpooner=44:e2"
                    }
                }
            });

            Assert.True(complete.UseMechanic);
            Assert.Equal(SteamerTacticalActionKind.Evolution, complete.Kind);
            Assert.Equal(120d, complete.Advantage);
            Assert.Equal(3218, complete.FollowUpSpellId);

            var candidate = new AdventurerCandidate { SpellId = 3215 };
            SteamerTacticalCandidateAdapter.Apply(candidate, complete);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(AdventurerCandidatePriority.StrategicSetup, candidate.MechanicPriority);

            var memory = new SteamerTurnPlanMemory();
            memory.RememberIntent("target=10;harpooner=44:e2", complete);

            Assert.True(memory.TryGetIntent("target=10;harpooner=44:e2", out var remembered));
            Assert.Equal(complete.IntentSignature, remembered.IntentSignature);
            Assert.False(memory.TryGetIntent("target=10;harpooner=44:e3", out _));
            Assert.False(memory.TryGetIntent("target=10;harpooner=44:e2", out _));
        }

        private static SteamerTacticalOption Turret(
            SteamerTacticalActionKind kind,
            int spellId,
            double payoff)
        {
            return new SteamerTacticalOption
            {
                Kind = kind,
                SpellId = spellId,
                IsLegal = true,
                HasRealEffect = true,
                IsNonBlocking = true,
                ImmediateValue = payoff
            };
        }
    }
}

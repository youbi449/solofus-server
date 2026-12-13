using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class IopBurstPlanEvaluatorTests
    {
        [Fact]
        public void PuissanceThenBurst_BeatsAnAlreadyCastableSimpleTurn()
        {
            var evaluation = IopBurstPlanEvaluator.Evaluate(new IopBurstSnapshot
            {
                AvailableAp = 12,
                TargetLife = 1000,
                Puissance = new IopBoostEffect
                {
                    SpellId = 153,
                    ApCost = 3,
                    PowerBonus = 100,
                    Duration = 2,
                    IsCastable = true
                },
                Hits = new[]
                {
                    new IopBurstHit
                    {
                        SpellId = 141,
                        ApCost = 3,
                        DamageWithoutBoost = 100,
                        DamagePer100Power = 100,
                        MaxCastPerTurn = 3,
                        MaxCastPerTarget = 3,
                        IsCastable = true
                    }
                }
            });

            Assert.Equal(IopBurstPlanKind.PuissanceThenBurst, evaluation.Kind);
            Assert.Equal(300d, evaluation.BestSimpleDamage);
            Assert.Equal(600d, evaluation.SelectedDamage);
            Assert.Equal(300d, evaluation.Advantage);
            Assert.Equal(153, evaluation.SetupSpellId);
            Assert.Equal(141, evaluation.FollowUpSpellId);

            var candidate = new AdventurerCandidate
            {
                SpellId = 153,
                ApCost = 3,
                TargetsCaster = true
            };
            IopBurstSetupCandidateAdapter.Apply(candidate, evaluation);

            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(evaluation.Advantage, candidate.MechanicPayoffScore);
            Assert.Equal(evaluation.SelectedDamage, candidate.ExpectedPayoff);
            Assert.Equal(141, candidate.PlannedFollowUpSpellId);
            Assert.Equal(3, candidate.PlannedFollowUpApCost);
        }

        [Fact]
        public void SimpleLethalTurn_IsPreferredOverBothBoosts()
        {
            var evaluation = IopBurstPlanEvaluator.Evaluate(new IopBurstSnapshot
            {
                AvailableAp = 12,
                TargetLife = 250,
                Puissance = new IopBoostEffect
                {
                    SpellId = 153,
                    ApCost = 3,
                    PowerBonus = 100,
                    Duration = 2,
                    IsCastable = true
                },
                Precipitation = new IopBoostEffect
                {
                    SpellId = 149,
                    ApCost = 2,
                    GrantedAp = 5,
                    Duration = 1,
                    IsCastable = true
                },
                Hits = new[]
                {
                    new IopBurstHit
                    {
                        SpellId = 141,
                        ApCost = 3,
                        DamageWithoutBoost = 100,
                        DamagePer100Power = 100,
                        MaxCastPerTurn = 3,
                        MaxCastPerTarget = 3,
                        IsCastable = true
                    }
                }
            });

            Assert.Equal(IopBurstPlanKind.SimpleTurn, evaluation.Kind);
            Assert.Equal(300d, evaluation.SelectedDamage);
            Assert.Equal(0, evaluation.SetupSpellId);
            Assert.Equal("simple turn is lethal", evaluation.Reason);

            var rejectedBoost = new AdventurerCandidate
            {
                SpellId = 153,
                ApCost = 3,
                TargetsCaster = true
            };
            IopBurstSetupCandidateAdapter.Apply(rejectedBoost, evaluation);
            Assert.False(rejectedBoost.MechanicPayoffEvaluated);
        }

        [Fact]
        public void ChargedColere_IsNeverSacrificedToPrecipitationOrPuissance()
        {
            var precipitationWithoutColere = IopBurstPlanEvaluator.Evaluate(new IopBurstSnapshot
            {
                AvailableAp = 6,
                TargetLife = 2000,
                Precipitation = new IopBoostEffect
                {
                    SpellId = 149,
                    ApCost = 2,
                    GrantedAp = 5,
                    Duration = 1,
                    IsCastable = true
                },
                Hits = new[]
                {
                    new IopBurstHit
                    {
                        SpellId = 141,
                        ApCost = 3,
                        DamageWithoutBoost = 150,
                        MaxCastPerTurn = 3,
                        MaxCastPerTarget = 3,
                        IsCastable = true
                    }
                }
            });

            Assert.Equal(IopBurstPlanKind.PrecipitationThenBurst, precipitationWithoutColere.Kind);
            Assert.Equal(450d, precipitationWithoutColere.SelectedDamage);

            var evaluation = IopBurstPlanEvaluator.Evaluate(new IopBurstSnapshot
            {
                AvailableAp = 12,
                TargetLife = 2000,
                Puissance = new IopBoostEffect
                {
                    SpellId = 153,
                    ApCost = 3,
                    PowerBonus = 100,
                    Duration = 2,
                    IsCastable = true
                },
                Precipitation = new IopBoostEffect
                {
                    SpellId = 149,
                    ApCost = 2,
                    GrantedAp = 5,
                    Duration = 1,
                    IsCastable = true
                },
                Hits = new[]
                {
                    new IopBurstHit
                    {
                        SpellId = 159,
                        ApCost = 7,
                        DamageWithoutBoost = 900,
                        MaxCastPerTurn = 1,
                        MaxCastPerTarget = 1,
                        IsCastable = true,
                        IsChargedColere = true,
                        IsCompatibleWithPrecipitation = false
                    },
                    new IopBurstHit
                    {
                        SpellId = 141,
                        ApCost = 3,
                        DamageWithoutBoost = 150,
                        DamagePer100Power = 200,
                        MaxCastPerTurn = 3,
                        MaxCastPerTarget = 3,
                        IsCastable = true
                    }
                }
            });

            Assert.Equal(IopBurstPlanKind.ChargedColere, evaluation.Kind);
            Assert.Equal(159, evaluation.FollowUpSpellId);
            Assert.Equal(0, evaluation.SetupSpellId);
            Assert.Equal(900d, evaluation.SelectedDamage);
            Assert.Equal("charged colere is ready", evaluation.Reason);
        }
    }
}

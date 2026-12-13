using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerContractAwarePlanningTests
    {
        [Fact]
        public void BuildPlan_IgnoresInflatedDamageWhenContractPredictsNoUsefulEffect()
        {
            var noEffect = DamageCandidate(158, 2, 700, 1000);
            noEffect.ContractOutcome = new AdventurerContractOutcome(false, "effect.wrong_target");

            var realDamage = DamageCandidate(157, 3, 180, 100);
            realDamage.ContractOutcome = new AdventurerContractOutcome(true, null);

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { noEffect, realDamage },
                availableAp: 3,
                availableMp: 0);

            Assert.NotNull(plan);
            Assert.Single(plan.Actions);
            Assert.Equal(157, plan.Actions[0].SpellId);
        }

        [Fact]
        public void TurnCoordinator_RequiresAnActionBeforePlanningAnotherMove()
        {
            var coordinator = new AdventurerTurnCoordinator();
            coordinator.BeginTurn(100, 11, 6);

            coordinator.RecordMovement("retreat");
            Assert.False(coordinator.CanPlanMovement);

            coordinator.RecordAction();
            Assert.True(coordinator.CanPlanMovement);
        }

        [Theory]
        [InlineData(TargetPredicateKind.UnknownCriterion)]
        [InlineData(TargetPredicateKind.JustSummoned)]
        public void ContractWithRuntimeOnlyPredicate_IsNotAConclusiveNoEffect(
            TargetPredicateKind predicateKind)
        {
            var level = new SpellLevelMechanicalContract();
            level.NormalEffects.Add(new SpellEffectContract
            {
                TargetPredicate = new TargetPredicateNode { Kind = predicateKind }
            });

            Assert.True(AdventurerContractOutcomeEvaluator.HasRuntimeOnlyTargetPredicate(level));
        }

        [Fact]
        public void RuntimeOnlyPredicate_DoesNotHideAKnownFalseAndCondition()
        {
            var predicate = new TargetPredicateNode { Kind = TargetPredicateKind.And };
            predicate.Children.Add(new TargetPredicateNode { Kind = TargetPredicateKind.UnknownCriterion });
            predicate.Children.Add(new TargetPredicateNode { Kind = TargetPredicateKind.TargetType });

            var couldMatch = AdventurerContractOutcomeEvaluator.CouldMatchWithRuntimeOnlyPredicate(
                predicate,
                known => known.Kind != TargetPredicateKind.TargetType);

            Assert.False(couldMatch);
        }

        [Fact]
        public void Effect1019_WithResolvedSubSpell_IsAnImmediateCasterExecutableEdge()
        {
            Assert.True(AdventurerContractOutcomeEvaluator.IsImmediateCasterSubSpellEffect(
                new SpellEffectContract
                {
                    RawEffectId = (int)EffectsEnum.Effect_1019,
                    SubSpellId = 13992,
                    SubSpellLevel = 1
                }));
        }

        [Theory]
        [InlineData((int)EffectsEnum.Effect_1019, null)]
        [InlineData((int)EffectsEnum.Effect_2794, 13992)]
        public void ImmediateCasterExecutableEdge_DoesNotBroadenOtherExecuteSpellSemantics(
            int rawEffectId,
            int? subSpellId)
        {
            Assert.False(AdventurerContractOutcomeEvaluator.IsImmediateCasterSubSpellEffect(
                new SpellEffectContract
                {
                    RawEffectId = rawEffectId,
                    SubSpellId = subSpellId,
                    SubSpellLevel = 1
                }));
        }

        [Fact]
        public void CellActionContract_AllowsKnownSummonWithHarmlessAuxiliaryOutcomes()
        {
            var auxiliaryOutcomes = new[]
            {
                OutcomeContractKind.Unsupported,
                OutcomeContractKind.Unresolved,
                OutcomeContractKind.NoEffect
            };

            foreach (var auxiliary in auxiliaryOutcomes)
            {
                Assert.True(AdventurerContractOutcomeEvaluator.IsSafeCellActionOutcomeSet(
                    new[] { OutcomeContractKind.SummonCreated, auxiliary }));
            }
        }

        [Theory]
        [InlineData(OutcomeContractKind.Damage)]
        [InlineData(OutcomeContractKind.AllyDanger)]
        public void CellActionContract_RejectsDangerousMixedOutcomes(OutcomeContractKind dangerous)
        {
            Assert.False(AdventurerContractOutcomeEvaluator.IsSafeCellActionOutcomeSet(
                new[] { OutcomeContractKind.SummonCreated, dangerous }));
        }

        [Fact]
        public void CellActionContract_RejectsUnknownOutcomeKinds()
        {
            Assert.False(AdventurerContractOutcomeEvaluator.IsSafeCellActionOutcomeSet(
                new[] { OutcomeContractKind.SummonCreated, (OutcomeContractKind)999 }));
        }

        [Theory]
        [InlineData(false, true, true)]
        [InlineData(true, false, true)]
        [InlineData(false, false, false)]
        public void KarchamContract_KeepsItsRealCarryAndThrowModes(
            bool casterIsCarrying,
            bool hasActorTarget,
            bool expected)
        {
            var level = new SpellLevelMechanicalContract();
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = (int)Stump.DofusProtocol.Enums.EffectsEnum.Effect_Carry
            });
            level.NormalEffects.Add(new SpellEffectContract
            {
                RawEffectId = (int)Stump.DofusProtocol.Enums.EffectsEnum.Effect_Throw
            });

            Assert.Equal(
                expected,
                AdventurerContractOutcomeEvaluator.HasVerifiedCarryOrThrowOutcome(
                    level,
                    casterIsCarrying,
                    hasActorTarget));
        }

        [Theory]
        [InlineData(13528)]
        [InlineData(13571)]
        [InlineData(14396)]
        [InlineData(13531)]
        public void SadidaWaterContract_AllowsVerifiedWaterDamageOnAnEnemy(int spellId)
        {
            Assert.True(AdventurerContractOutcomeEvaluator.HasVerifiedSadidaWaterOffensiveOutcome(
                DamageContract(3),
                PlayableBreedEnum.Sadida,
                spellId,
                hasEnemyTarget: true));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Cra, 13528, 3, true)]
        [InlineData(PlayableBreedEnum.Sadida, 13528, 2, true)]
        [InlineData(PlayableBreedEnum.Sadida, 13528, 3, false)]
        [InlineData(PlayableBreedEnum.Sadida, 13518, 3, true)]
        public void SadidaWaterContract_DoesNotBroadenTheOffensiveRiskException(
            PlayableBreedEnum breed,
            int spellId,
            int effectElement,
            bool hasEnemyTarget)
        {
            Assert.False(AdventurerContractOutcomeEvaluator.HasVerifiedSadidaWaterOffensiveOutcome(
                DamageContract(effectElement),
                breed,
                spellId,
                hasEnemyTarget));
        }

        [Fact]
        public void PlannerBudget_AllowsTheBoundedSearchToFinishOnNormalLocalHardware()
        {
            Assert.True(Settings.AdventurerPlannerBudgetMilliseconds >= 5000);
        }

        private static AdventurerCandidate DamageCandidate(int spellId, int apCost, int damage, double score)
        {
            return new AdventurerCandidate
            {
                SpellId = spellId,
                ApCost = apCost,
                IsDamage = true,
                EstimatedDamage = damage,
                Score = score,
                Semantic = new SpellSemantic
                {
                    MaxCastPerTurn = 1,
                    MaxCastPerTarget = 1
                }
            };
        }

        private static SpellLevelMechanicalContract DamageContract(int effectElement)
        {
            var contract = new SpellLevelMechanicalContract();
            var effect = new SpellEffectContract
            {
                EffectElement = effectElement
            };
            effect.ExpectedOutcomes.Add(new OutcomeContract
            {
                Kind = OutcomeContractKind.Damage
            });
            contract.NormalEffects.Add(effect);
            return contract;
        }
    }
}

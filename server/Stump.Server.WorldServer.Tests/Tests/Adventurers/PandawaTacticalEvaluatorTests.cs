using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Casts.Panda;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class PandawaTacticalEvaluatorTests
    {
        [Fact]
        public void ProjectedCarrierStateUnlocksKarchamCriterionForThrow()
        {
            Assert.True(AdventurerActions.ShouldBypassRequiredStateAfterProjection(
                new int[0],
                "HS=3|(HS=3531&HS!1&HS!534&HS!661&HS!8)",
                3));
            Assert.False(AdventurerActions.ShouldBypassRequiredStateAfterProjection(
                new int[0],
                "HS=3531&HS!3",
                3));
        }

        [Fact]
        public void KarchamChamrak_SelectsExactlyOneMovementModeAndLetsCarryOwnStateTransition()
        {
            Assert.True(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_Carry,
                0,
                throwMode: false));
            Assert.False(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_Throw,
                0,
                throwMode: false));
            Assert.False(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_AddState,
                (int)SpellStatesEnum.PORTEUR_3,
                throwMode: false));

            Assert.False(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_Carry,
                0,
                throwMode: true));
            Assert.True(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_Throw,
                0,
                throwMode: true));
            Assert.False(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_AddState,
                (int)SpellStatesEnum.PORTEUR_3,
                throwMode: true));
            Assert.True(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_SpellRangeIncrease,
                0,
                throwMode: false));
            Assert.False(KarchamChamrak.KeepEffectForMode(
                EffectsEnum.Effect_SpellRangeIncrease,
                0,
                throwMode: true));
        }

        [Fact]
        public void EnemyCarry_AcceptsWhenThrowMakesPandatakHitTwoEnemiesAndImprovesTeamTurn()
        {
            var evaluation = PandawaTacticalEvaluator.EvaluateTeamCarry(
                new PandawaTeamCarrySnapshot
                {
                    BoardSignature = "map=177475586|pandawa=395|enemy-a=409|enemy-b=368",
                    BestTeamTurnValue = 3900d,
                    CarryPlans = new[]
                    {
                        new PandawaCarryPlan
                        {
                            TargetId = 42d,
                            ThrowCellId = 381,
                            CarryApCost = 1,
                            ThrowApCost = 1,
                            FollowUpSpellId = 703,
                            FollowUpApCost = 4,
                            FollowUpDamage = 6000d,
                            TeamTurnValue = 6000d,
                            BoardSignature = "map=177475586|pandawa=395|enemy-a=409|enemy-b=368",
                            IsCarryLegal = true,
                            IsThrowLegal = true,
                            IsThrowCellFree = true,
                            IsThrowCellSafe = true,
                            IsCasterSafe = true,
                            AreAlliesSafe = true
                        }
                    }
                });

            Assert.True(evaluation.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Carry, evaluation.Kind);
            Assert.Equal(42d, evaluation.TargetId);
            Assert.Equal((short)381, evaluation.ThrowCellId);
            Assert.Equal(703, evaluation.FollowUpSpellId);
            Assert.Equal(3900d, evaluation.BestSimpleDamage);
            Assert.Equal(6000d, evaluation.SelectedDamage);
            Assert.Equal(2100d, evaluation.Advantage);
            Assert.Equal(
                "map=177475586|pandawa=395|enemy-a=409|enemy-b=368",
                evaluation.BoardSignature);
            Assert.Equal("carry and safe throw improve the proven team turn", evaluation.Reason);
        }

        [Fact]
        public void EnemyCarry_RejectsWhenGainDoesNotBeatBaselineOrFinalCellEndangersAlly()
        {
            var evaluation = PandawaTacticalEvaluator.EvaluateTeamCarry(
                new PandawaTeamCarrySnapshot
                {
                    BoardSignature = "board-a",
                    BestTeamTurnValue = 3900d,
                    CarryPlans = new[]
                    {
                        new PandawaCarryPlan
                        {
                            TargetId = 42d,
                            ThrowCellId = 381,
                            CarryApCost = 1,
                            ThrowApCost = 1,
                            FollowUpSpellId = 703,
                            FollowUpApCost = 4,
                            FollowUpDamage = 3900d,
                            TeamTurnValue = 3900d,
                            BoardSignature = "board-a",
                            IsCarryLegal = true,
                            IsThrowLegal = true,
                            IsThrowCellFree = true,
                            IsThrowCellSafe = true,
                            IsCasterSafe = true,
                            AreAlliesSafe = true
                        },
                        new PandawaCarryPlan
                        {
                            TargetId = 43d,
                            ThrowCellId = 396,
                            CarryApCost = 1,
                            ThrowApCost = 1,
                            FollowUpSpellId = 703,
                            FollowUpApCost = 4,
                            FollowUpDamage = 6000d,
                            TeamTurnValue = 6000d,
                            BoardSignature = "board-a",
                            IsCarryLegal = true,
                            IsThrowLegal = true,
                            IsThrowCellFree = true,
                            IsThrowCellSafe = true,
                            IsCasterSafe = true,
                            AreAlliesSafe = false
                        }
                    }
                });

            Assert.False(evaluation.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Carry, evaluation.Kind);
            Assert.Equal(3900d, evaluation.BestSimpleDamage);
            Assert.Equal(3900d, evaluation.SelectedDamage);
            Assert.Equal("carry destination endangers caster or ally", evaluation.Reason);
        }

        [Fact]
        public void AllyCarry_RescuesLethalThreatThenInvalidatesWhenBoardOrCellChanges()
        {
            var plan = new PandawaCarryPlan
            {
                TargetId = 84d,
                ThrowCellId = 381,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 703,
                FollowUpCellId = 424,
                FollowUpApCost = 4,
                FollowUpDamage = 2000d,
                TeamTurnValue = 4200d,
                BoardSignature = "board-safe-rescue",
                IsAllyTarget = true,
                PreventsLethalDamage = true,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true,
                IsCasterSafe = true,
                AreAlliesSafe = true
            };
            var evaluation = PandawaTacticalEvaluator.EvaluateTeamCarry(
                new PandawaTeamCarrySnapshot
                {
                    BoardSignature = "board-safe-rescue",
                    BestTeamTurnValue = 2000d,
                    CarryPlans = new[] { plan }
                });
            var intent = PandawaMechanicAdvisor.CreatePendingThrowIntent(evaluation, plan);
            var invalidated = PandawaTacticalEvaluator.EvaluatePendingThrow(
                new PandawaPendingThrowSnapshot
                {
                    Intent = intent,
                    BoardSignature = "board-changed-before-throw",
                    AvailableAp = 11,
                    IsCarrying = true,
                    CarriedTargetId = 84d,
                    IsThrowLegal = true,
                    IsThrowCellFree = true,
                    IsThrowCellSafe = true
                });

            Assert.True(evaluation.Accepted);
            Assert.Equal("board-safe-rescue", intent.BoardSignature);
            Assert.True(intent.Active);
            Assert.False(invalidated.Accepted);
            Assert.True(invalidated.ShouldInvalidateIntent);
            Assert.Equal("team carry board changed", invalidated.Reason);
        }

        [Fact]
        public void SafeCarryThatDoesNotBeatSimpleDamage_ReturnsTheExactRefusal()
        {
            var evaluation = PandawaTacticalEvaluator.EvaluateCarry(
                new PandawaTacticalSnapshot
                {
                    AvailableAp = 12,
                    TargetLife = 50000,
                    BestSimpleSpellId = 9739,
                    BestSimpleDamage = 2966d,
                    CarryPlans = new[]
                    {
                        new PandawaCarryPlan
                        {
                            TargetId = 42d,
                            ThrowCellId = 380,
                            CarryApCost = 1,
                            ThrowApCost = 1,
                            FollowUpSpellId = 9739,
                            FollowUpApCost = 3,
                            FollowUpDamage = 2966d,
                            IsCarryLegal = true,
                            IsThrowLegal = true,
                            IsThrowCellFree = true,
                            IsThrowCellSafe = true
                        }
                    }
                });

            Assert.False(evaluation.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Carry, evaluation.Kind);
            Assert.Equal(42d, evaluation.TargetId);
            Assert.Equal((short)380, evaluation.ThrowCellId);
            Assert.Equal(9739, evaluation.FollowUpSpellId);
            Assert.Equal(2966d, evaluation.BestSimpleDamage);
            Assert.Equal(2966d, evaluation.SelectedDamage);
            Assert.Equal("carry and throw do not improve damage", evaluation.Reason);
        }

        [Fact]
        public void RejectedCarryProbe_UsesOneLegalPlanAndReportsOneCandidateWithNoPayoff()
        {
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                new[] { PandawaMechanicAdvisor.Karcham },
                new[] { PandawaMechanicAdvisor.Karcham },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(
                        PandawaMechanicAdvisor.Karcham,
                        null,
                        new SpellSemantic
                        {
                            SpellId = PandawaMechanicAdvisor.Karcham,
                            ApCost = 1
                        })
                });
            var sequence = new PandawaCarryPlan
            {
                TargetId = 42d,
                ThrowCellId = 380,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 9739,
                FollowUpApCost = 3,
                FollowUpDamage = 2966d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            };
            var rejection = PandawaTacticalEvaluator.EvaluateCarry(
                new PandawaTacticalSnapshot
                {
                    AvailableAp = 12,
                    TargetLife = 50000,
                    BestSimpleSpellId = 9739,
                    BestSimpleDamage = 2966d,
                    CarryPlans = new[] { sequence }
                });
            var targetCell = new Cell(9) { Id = 409 };

            var probe = PandawaMechanicAdvisor.BuildRejectedCarryProbe(
                actions,
                rejection,
                sequence,
                new AdventurerCastPlan
                {
                    SpellId = PandawaMechanicAdvisor.Karcham,
                    CastCell = targetCell,
                    MovementCost = 0
                });
            string reason;
            var rejected = new PandawaAdventurerPolicy()
                .TryRejectCandidate(null, probe, out reason);
            probe.RejectionReason = reason;
            var trace = new AdventurerDecisionTrace("Pandawa", AdventurerElement.Earth);
            trace.RecordSpellRejections(new[] { probe });
            var reportEvidence = Assert.Single(trace.SpellRejections);

            Assert.NotNull(probe);
            Assert.Equal(PandawaMechanicAdvisor.Karcham, probe.SpellId);
            Assert.Equal(42d, probe.TargetId);
            Assert.Same(targetCell, probe.CastCell);
            Assert.False(probe.MechanicPayoffEvaluated);
            Assert.Equal(0d, probe.MechanicPayoffScore);
            Assert.Equal(0d, probe.ExpectedPayoff);
            Assert.True(rejected);
            Assert.Equal("carry and throw do not improve damage", reason);
            Assert.Equal(PandawaMechanicAdvisor.Karcham, reportEvidence.SpellId);
            Assert.Equal(1, reportEvidence.CandidateCount);
            Assert.Equal(
                new[] { "carry and throw do not improve damage" },
                reportEvidence.Reasons);
        }

        [Fact]
        public void CarryExposure_IsRejectedBesideZatoButNormalOnlyForARealDamageGain()
        {
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                new[] { PandawaMechanicAdvisor.Karcham },
                new[] { PandawaMechanicAdvisor.Karcham },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(
                        PandawaMechanicAdvisor.Karcham,
                        null,
                        new SpellSemantic
                        {
                            SpellId = PandawaMechanicAdvisor.Karcham,
                            ApCost = 1
                        })
                });
            var targetCell = new Cell(9) { Id = 409 };
            var castPlan = new AdventurerCastPlan
            {
                SpellId = PandawaMechanicAdvisor.Karcham,
                CastCell = targetCell,
                MovementCost = 0
            };
            var equalCarry = new PandawaCarryPlan
            {
                TargetId = 42d,
                ThrowCellId = 380,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 9739,
                FollowUpApCost = 3,
                FollowUpDamage = 600d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            };
            var setup = new PandawaSetupPlan
            {
                Kind = PandawaTacticalIntentKind.Bombance,
                SpellId = 12804,
                ApCost = 2,
                EffectDuration = 2,
                ChangesState = true,
                FollowUpSpellId = 12797,
                FollowUpApCost = 4,
                ProjectedDamage = 7010d,
                IsCastable = true
            };
            var snapshot = new PandawaTacticalSnapshot
            {
                AvailableAp = 12,
                TargetLife = 50000,
                BestSimpleSpellId = 9739,
                BestSimpleDamage = 600d,
                CarryPlans = new[] { equalCarry },
                SetupPlans = new[] { setup }
            };
            var selected = PandawaTacticalEvaluator.Evaluate(snapshot);
            var rejectedCarry = PandawaTacticalEvaluator.EvaluateCarry(snapshot);
            var probe = PandawaMechanicAdvisor.BuildCarryExposureProposal(
                actions,
                rejectedCarry,
                equalCarry,
                castPlan);

            var improvingCarry = new PandawaCarryPlan
            {
                TargetId = 42d,
                ThrowCellId = 380,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 703,
                FollowUpCellId = 424,
                FollowUpApCost = 4,
                FollowUpDamage = 900d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            };
            var acceptedCarry = PandawaTacticalEvaluator.EvaluateCarry(
                new PandawaTacticalSnapshot
                {
                    AvailableAp = 12,
                    TargetLife = 50000,
                    BestSimpleSpellId = 9739,
                    BestSimpleDamage = 600d,
                    CarryPlans = new[] { improvingCarry }
                });
            var normal = PandawaMechanicAdvisor.BuildCarryExposureProposal(
                actions,
                acceptedCarry,
                improvingCarry,
                castPlan);

            Assert.Equal(PandawaTacticalIntentKind.Bombance, selected.Kind);
            Assert.Equal(6410d, selected.Advantage);
            Assert.NotNull(probe);
            Assert.False(probe.MechanicPayoffEvaluated);
            Assert.NotNull(normal);
            Assert.True(normal.MechanicPayoffEvaluated);
            Assert.Equal(300d, normal.MechanicPayoffScore);
        }

        [Fact]
        public void SafeCarryAndThrowThatOpensMoreDamage_ReturnsTheExactTwoStepPlan()
        {
            var evaluation = PandawaTacticalEvaluator.Evaluate(new PandawaTacticalSnapshot
            {
                AvailableAp = 12,
                TargetLife = 2000,
                BestSimpleSpellId = 703,
                BestSimpleDamage = 600d,
                CarryPlans = new[]
                {
                    new PandawaCarryPlan
                    {
                        TargetId = 42d,
                        ThrowCellId = 380,
                        CarryApCost = 1,
                        ThrowApCost = 1,
                        FollowUpSpellId = 703,
                        FollowUpApCost = 4,
                        FollowUpDamage = 900d,
                        IsCarryLegal = true,
                        IsThrowLegal = true,
                        IsThrowCellFree = true,
                        IsThrowCellSafe = true
                    }
                }
            });

            Assert.True(evaluation.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Carry, evaluation.Kind);
            Assert.Equal(42d, evaluation.TargetId);
            Assert.Equal((short)380, evaluation.ThrowCellId);
            Assert.Equal(703, evaluation.FollowUpSpellId);
            Assert.Equal(900d, evaluation.SelectedDamage);
            Assert.Equal(300d, evaluation.Advantage);
            Assert.Equal("carry and safe throw open stronger dominant damage", evaluation.Reason);
        }

        [Fact]
        public void PendingThrow_IsKeptOnlyForTheSameCarriedTargetAndSafeFreeCell()
        {
            var intent = new PandawaTurnIntent
            {
                TargetId = 42d,
                ThrowCellId = 380,
                ThrowApCost = 1,
                FollowUpSpellId = 703,
                FollowUpApCost = 4,
                SelectedDamage = 900d,
                Advantage = 300d,
                Active = true
            };

            var kept = PandawaTacticalEvaluator.EvaluatePendingThrow(new PandawaPendingThrowSnapshot
            {
                Intent = intent,
                AvailableAp = 11,
                IsCarrying = true,
                CarriedTargetId = 42d,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            });
            var invalidated = PandawaTacticalEvaluator.EvaluatePendingThrow(new PandawaPendingThrowSnapshot
            {
                Intent = intent,
                AvailableAp = 11,
                IsCarrying = true,
                CarriedTargetId = 42d,
                IsThrowLegal = true,
                IsThrowCellFree = false,
                IsThrowCellSafe = true
            });

            Assert.True(kept.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Throw, kept.Kind);
            Assert.Equal((short)380, kept.ThrowCellId);
            Assert.Equal(703, kept.FollowUpSpellId);
            Assert.False(kept.ShouldInvalidateIntent);
            Assert.False(invalidated.Accepted);
            Assert.True(invalidated.ShouldInvalidateIntent);
            Assert.Equal("planned throw cell is no longer free", invalidated.Reason);
        }

        [Fact]
        public void RealSetupEffects_SelectTheBestSafeSequence_ButNeverReplaceSimpleLethal()
        {
            var setupPlans = new[]
            {
                new PandawaSetupPlan
                {
                    Kind = PandawaTacticalIntentKind.Bombance,
                    SpellId = 9740,
                    ApCost = 2,
                    EffectDuration = 2,
                    ChangesState = true,
                    FollowUpSpellId = 687,
                    FollowUpApCost = 3,
                    ProjectedDamage = 800d,
                    IsCastable = true
                },
                new PandawaSetupPlan
                {
                    Kind = PandawaTacticalIntentKind.Pandanlku,
                    SpellId = 704,
                    ApCost = 2,
                    EffectDuration = 2,
                    GrantedMp = 3,
                    OpensSafeMovement = true,
                    FollowUpSpellId = 690,
                    FollowUpApCost = 3,
                    ProjectedDamage = 850d,
                    IsCastable = true
                }
            };
            var bestSetup = PandawaTacticalEvaluator.Evaluate(new PandawaTacticalSnapshot
            {
                AvailableAp = 12,
                TargetLife = 2000,
                BestSimpleSpellId = 699,
                BestSimpleDamage = 600d,
                SetupPlans = setupPlans
            });
            var lethalSimple = PandawaTacticalEvaluator.Evaluate(new PandawaTacticalSnapshot
            {
                AvailableAp = 12,
                TargetLife = 550,
                BestSimpleSpellId = 699,
                BestSimpleDamage = 600d,
                SetupPlans = setupPlans
            });

            Assert.True(bestSetup.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.Pandanlku, bestSetup.Kind);
            Assert.Equal(704, bestSetup.SetupSpellId);
            Assert.Equal(690, bestSetup.FollowUpSpellId);
            Assert.Equal(850d, bestSetup.SelectedDamage);
            Assert.Equal(250d, bestSetup.Advantage);
            Assert.Equal("pandanlku setup beats simple damage", bestSetup.Reason);
            Assert.False(lethalSimple.Accepted);
            Assert.Equal(PandawaTacticalIntentKind.SimpleDamage, lethalSimple.Kind);
            Assert.Equal("simple damage is lethal", lethalSimple.Reason);
        }

        [Fact]
        public void TeamCarryProposalKeepsIncrementalScoreAndUsesAbsoluteValueOnlyForWholeTurnComparison()
        {
            var semantic = new SpellSemantic
            {
                SpellId = PandawaMechanicAdvisor.Karcham,
                ApCost = 1
            };
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                new[] { PandawaMechanicAdvisor.Karcham },
                new[] { PandawaMechanicAdvisor.Karcham },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(PandawaMechanicAdvisor.Karcham, null, semantic)
                });
            var sequence = new PandawaCarryPlan
            {
                TargetId = 42d,
                ThrowCellId = 409,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 12797,
                FollowUpCellId = 409,
                FollowUpApCost = 4,
                FollowUpDamage = 9060d,
                TeamTurnValue = 9060d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true,
                IsCasterSafe = true,
                AreAlliesSafe = true
            };
            var evaluation = PandawaTacticalEvaluator.EvaluateTeamCarry(new PandawaTeamCarrySnapshot
            {
                BestTeamTurnValue = 4530d,
                CarryPlans = new[] { sequence }
            });

            var candidate = PandawaMechanicAdvisor.BuildTeamCarryProposal(
                actions,
                evaluation,
                sequence,
                new AdventurerCastPlan
                {
                    SpellId = PandawaMechanicAdvisor.Karcham,
                    CastCell = new Cell(9) { Id = 380 }
                });

            Assert.NotNull(candidate);
            Assert.Equal(4530d, evaluation.Advantage);
            Assert.Equal(9060d, evaluation.SelectedDamage);
            Assert.Equal(4530d, candidate.MechanicPayoffScore);
            Assert.Equal(9060d, candidate.ExpectedPayoff);
            Assert.Equal(PandawaMechanicAdvisor.TeamCarryIntentSource, candidate.IntentSource);

            var advisor = new PandawaMechanicAdvisor();
            var simplePlan = new AdventurerTurnPlan(
                null,
                new AdventurerCandidate[0],
                plannedApCost: 12,
                plannedMpCost: 0,
                score: 7144d,
                estimatedDamage: 7144d);
            var strongerSimplePlan = new AdventurerTurnPlan(
                null,
                new AdventurerCandidate[0],
                plannedApCost: 12,
                plannedMpCost: 0,
                score: 10000d,
                estimatedDamage: 10000d);

            Assert.True(advisor.IsWholeTurnProposal(candidate));
            Assert.True(advisor.ShouldUseWholeTurnProposal(candidate, simplePlan));
            Assert.False(advisor.ShouldUseWholeTurnProposal(candidate, strongerSimplePlan));
        }

        [Fact]
        public void AcceptedCarryThenPendingThrow_BuildsTheExactRealCandidates()
        {
            var semantic = new SpellSemantic
            {
                SpellId = PandawaMechanicAdvisor.Karcham,
                ApCost = 1
            };
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                new[] { PandawaMechanicAdvisor.Karcham },
                new[] { PandawaMechanicAdvisor.Karcham },
                spellFacts: new[]
                {
                    new AdventurerSpellFacts(PandawaMechanicAdvisor.Karcham, null, semantic)
                });
            var sequence = new PandawaCarryPlan
            {
                TargetId = 42d,
                ThrowCellId = 380,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 703,
                FollowUpCellId = 424,
                FollowUpApCost = 4,
                FollowUpDamage = 900d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            };
            var carryEvaluation = PandawaTacticalEvaluator.Evaluate(new PandawaTacticalSnapshot
            {
                AvailableAp = 12,
                TargetLife = 2000,
                BestSimpleSpellId = 699,
                BestSimpleDamage = 600d,
                CarryPlans = new[] { sequence }
            });
            var targetCell = new Cell(9) { Id = 279 };
            var carry = PandawaMechanicAdvisor.BuildCarryProposal(
                actions,
                carryEvaluation,
                sequence,
                new AdventurerCastPlan
                {
                    SpellId = PandawaMechanicAdvisor.Karcham,
                    CastCell = targetCell
                });
            var intent = PandawaMechanicAdvisor.CreatePendingThrowIntent(
                carryEvaluation,
                sequence);
            var throwEvaluation = PandawaTacticalEvaluator.EvaluatePendingThrow(
                new PandawaPendingThrowSnapshot
                {
                    Intent = intent,
                    AvailableAp = 11,
                    IsCarrying = true,
                    CarriedTargetId = 42d,
                    IsThrowLegal = true,
                    IsThrowCellFree = true,
                    IsThrowCellSafe = true
                });
            var throwCell = new Cell(10) { Id = 380 };
            var throwCandidate = PandawaMechanicAdvisor.BuildThrowProposal(
                actions,
                throwEvaluation,
                intent,
                new AdventurerCastPlan
                {
                    SpellId = PandawaMechanicAdvisor.Karcham,
                    CastCell = throwCell
                });

            Assert.Equal(PandawaMechanicAdvisor.Karcham, carry.SpellId);
            Assert.Equal(42d, carry.TargetId);
            Assert.Same(targetCell, carry.CastCell);
            Assert.True(carry.MechanicPayoffEvaluated);
            Assert.Equal(300d, carry.MechanicPayoffScore);
            Assert.Equal(703, carry.PlannedFollowUpSpellId);
            Assert.True(intent.Active);
            Assert.Equal((short)380, intent.ThrowCellId);
            Assert.Equal((short)424, intent.FollowUpCellId);
            Assert.Equal(PandawaMechanicAdvisor.Karcham, throwCandidate.SpellId);
            Assert.Equal(0d, throwCandidate.TargetId);
            Assert.Same(throwCell, throwCandidate.CastCell);
            Assert.True(throwCandidate.MechanicPayoffEvaluated);
            Assert.Equal("keep exact safe throw after carry", throwCandidate.MechanicPayoffReason);
            Assert.Equal(
                AdventurerCandidatePriority.Emergency,
                throwCandidate.MechanicPriority);

            var followUpCell = new Cell(11) { Id = 424 };
            var followUpCandidate = PandawaMechanicAdvisor.BuildPendingFollowUpProposal(
                actions,
                intent,
                null,
                new AdventurerCastPlan
                {
                    SpellId = 703,
                    CastCell = followUpCell
                });

            Assert.Equal(703, followUpCandidate.SpellId);
            Assert.Same(followUpCell, followUpCandidate.CastCell);
            Assert.True(followUpCandidate.IsDamage);
            Assert.Equal(
                AdventurerCandidatePriority.Emergency,
                followUpCandidate.MechanicPriority);
        }

        [Fact]
        public void OccupiedPendingThrowCell_InvalidatesIntentAndBuildsNoCandidate()
        {
            var intent = new PandawaTurnIntent
            {
                TargetId = 42d,
                ThrowCellId = 380,
                ThrowApCost = 1,
                FollowUpSpellId = 703,
                FollowUpApCost = 4,
                SelectedDamage = 900d,
                Advantage = 300d,
                Active = true
            };
            var throwCell = new Cell(10) { Id = 380 };
            var proposal = PandawaMechanicAdvisor.BuildPendingThrowProposal(
                null,
                new PandawaPendingThrowSnapshot
                {
                    Intent = intent,
                    AvailableAp = 11,
                    IsCarrying = true,
                    CarriedTargetId = 42d,
                    IsThrowLegal = true,
                    IsThrowCellFree = false,
                    IsThrowCellSafe = true
                },
                new AdventurerCastPlan
                {
                    SpellId = PandawaMechanicAdvisor.Karcham,
                    CastCell = throwCell
                });

            Assert.Null(proposal);
            Assert.False(intent.Active);
        }
        [Fact]
        public void LiveEnemyCell_RejectsNullContextCellOrMissingFighter()
        {
            Assert.False(PandawaAdventurerPolicy.IsLiveEnemyCell(null, new Cell(9) { Id = 279 }));

            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Fire);
            Assert.False(PandawaAdventurerPolicy.IsLiveEnemyCell(ctx, null));
            Assert.False(PandawaAdventurerPolicy.IsLiveEnemyCell(ctx, new Cell(9) { Id = 279 }));
        }
    }
}

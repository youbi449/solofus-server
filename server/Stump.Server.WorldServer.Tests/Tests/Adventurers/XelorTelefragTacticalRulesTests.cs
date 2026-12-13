using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class XelorTelefragTacticalRulesTests
    {
        [Fact]
        public void WaterUsesFrappeForAConsumableTelefragInsteadOfTheBlockedTeleportationLine()
        {
            Assert.Equal(
                13252,
                XelorTelefragTacticalRules.GetPreferredSetupSpell(AdventurerElement.Water));
        }

        [Fact]
        public void SetupOrderUsesTheSharedGeneratorCatalogForEveryElement()
        {
            Assert.Equal(
                new[] { 13252, 13288, 13249, 13294, 13245, 13281, 13299 },
                XelorTelefragTacticalRules.GetSetupSpellOrder(AdventurerElement.Fire));
            Assert.Equal(
                new[] { 13252, 13288, 13249, 13294, 13245, 13281, 13299 },
                XelorTelefragTacticalRules.GetSetupSpellOrder(AdventurerElement.Air));
        }

        [Fact]
        public void FireCanFallBackToLearnedFrappeWhenPerturbationIsNotLearned()
        {
            Assert.Contains(
                13252,
                XelorTelefragTacticalRules.GetSetupSpellOrder(AdventurerElement.Fire));
        }

        [Fact]
        public void TelefragRewardsTheOriginalSpellCasterInsteadOfTheMovedEnemy()
        {
            var rewardActorId = XelorTelefragTacticalRules.GetRewardActorId(
                spellCasterId: 10,
                movedActorId: 20,
                collidedActorId: 30);

            Assert.Equal(10, rewardActorId);
        }

        [Fact]
        public void Teleportation88MovesTheCasterAroundItsAnchorIntoTheEnemy()
        {
            var resolution = XelorTelefragTacticalRules.ResolveSymmetricMove(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                new XelorActorPosition(10, 4, 4),
                new XelorActorPosition(20, 5, 4),
                new[]
                {
                    new XelorActorPosition(10, 4, 4),
                    new XelorActorPosition(20, 5, 4),
                    new XelorActorPosition(30, 6, 4)
                });

            Assert.Equal(10, resolution.MovedActorId);
            Assert.Equal(6, resolution.DestinationX);
            Assert.Equal(4, resolution.DestinationY);
            Assert.Equal(30, resolution.CollidedActorId);
            Assert.Equal(10, resolution.RewardActorId);
        }

        [Fact]
        public void FrappeMovesTheEnemyAroundTheCasterIntoCompliceAndRewardsTheCaster()
        {
            var resolution = XelorTelefragTacticalRules.ResolveSymmetricMove(
                XelorSymmetricTeleportMode.MoveTargetAroundCaster,
                new XelorActorPosition(10, 4, 4),
                new XelorActorPosition(20, 6, 4),
                new[]
                {
                    new XelorActorPosition(10, 4, 4),
                    new XelorActorPosition(20, 6, 4),
                    new XelorActorPosition(30, 2, 4)
                });

            Assert.Equal(20, resolution.MovedActorId);
            Assert.Equal(2, resolution.DestinationX);
            Assert.Equal(4, resolution.DestinationY);
            Assert.Equal(30, resolution.CollidedActorId);
            Assert.Equal(10, resolution.RewardActorId);
        }

        [Fact]
        public void XelorAdvisorCanContributeAgainAfterACompliceReplan()
        {
            var advisor = new XelorTelefragAdvisor();

            Assert.IsAssignableFrom<IReplanSafeMechanicAdvisor>(advisor);
            Assert.True(BreedRotationBook.ShouldCollectMechanicIntent(
                replans: 1,
                isEliotrope: false,
                neutralAlreadyCast: false,
                isReplanSafeMechanicAdvisor: true));
        }

        [Fact]
        public void TemporalInstabilityIsNoLongerBlanketDeniedByTheRegistry()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Fire);

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(
                context,
                new AdventurerCandidate { SpellId = 13301, IsSetup = true }));
        }

        [Theory]
        [InlineData(1, 0, 0, true, 25d)]
        [InlineData(0, 1, 0, true, 20d)]
        [InlineData(2, 1, 0, true, 70d)]
        [InlineData(0, 0, 0, false, 0d)]
        [InlineData(1, 1, 1, false, 0d)]
        public void TemporalInstabilityRequiresMeasuredRollbackOrTelefragAndRejectsAllyRisk(
            int threatResetCount,
            int telefragCount,
            int unsafeAllyCount,
            bool expectedAccepted,
            double expectedScore)
        {
            var evaluation = XelorTelefragTacticalRules.EvaluateTemporalInstabilityEvidence(
                threatResetCount,
                telefragCount,
                unsafeAllyCount);

            Assert.Equal(expectedAccepted, evaluation.Accepted);
            Assert.Equal(expectedScore, evaluation.Score);
            if (unsafeAllyCount > 0)
                Assert.Contains("allied rollback", evaluation.Reason);
        }

        [Fact]
        public void RegistryRejectsTeleportation88WhenTheClaimedEnemyCellIsNotSymmetric()
        {
            var caster = CreateActor(10, 4, 4);
            var anchor = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 7, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", new List<FightActor> { caster, anchor });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13249,
                ApCost = 2,
                ReservedAp = 1,
                PlannedSetupSpellId = 13249,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                Target = anchor,
                CastCell = anchor.Cell,
                MoveCell = caster.Cell,
                ExpectedTargetCellId = enemy.Cell.Id,
                MechanicPayoffEvaluated = true,
                Reason = "advisor: xelor reason=element_telefrag_with_complice"
            };

            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Fact]
        public void RegistryAllowsTeleportation88ForARealSymmetricEnemyCollision()
        {
            var caster = CreateActor(10, 4, 4);
            var anchor = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", new List<FightActor> { caster, anchor });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13249,
                ApCost = 2,
                ReservedAp = 1,
                PlannedSetupSpellId = 13249,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                Target = anchor,
                CastCell = anchor.Cell,
                MoveCell = caster.Cell,
                ExpectedTargetCellId = enemy.Cell.Id,
                MechanicPayoffEvaluated = true,
                Reason = "generic movement"
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Fact]
        public void RegistryRejectsTeleportation88WithoutAnAffordableConsumerChain()
        {
            var caster = CreateActor(10, 4, 4);
            var anchor = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", new List<FightActor> { caster, anchor });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var incomplete = new AdventurerCandidate
            {
                SpellId = 13249,
                ApCost = 2,
                Target = anchor,
                CastCell = anchor.Cell,
                ExpectedTargetCellId = enemy.Cell.Id,
                MechanicPayoffEvaluated = true
            };

            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(context, incomplete));
        }

        [Fact]
        public void RegistryAllowsCompliceOnlyForACompleteAffordableTelefragChain()
        {
            var caster = CreateActor(10, 4, 4);
            var anchor = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", new List<FightActor> { caster });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13287,
                ApCost = 2,
                ReservedAp = 3,
                PlannedSetupSpellId = 13249,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                CastCell = anchor.Cell,
                ExpectedTargetCellId = enemy.Cell.Id,
                MechanicPayoffEvaluated = true
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Fact]
        public void RegistryRejectsCompliceWhenReservedApHidesAnUnaffordableFollowUp()
        {
            var caster = CreateActor(10, 4, 4);
            var anchor = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", new List<FightActor> { caster });
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13287,
                ApCost = 2,
                ReservedAp = 1,
                PlannedSetupSpellId = 13249,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                CastCell = anchor.Cell,
                ExpectedTargetCellId = enemy.Cell.Id,
                MechanicPayoffEvaluated = true
            };

            Assert.False(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Fact]
        public void APlayableTelefragStaysAheadOfADirectKill()
        {
            var choice = XelorTelefragTacticalRules.ChooseAttack(
                targetLife: 80,
                directDamageValue: 80d,
                telefragSequenceValue: 140d,
                createsTelefrag: true);

            Assert.Equal(XelorAttackChoice.TelefragSequence, choice);
        }

        [Fact]
        public void ARealNonLethalTelefragSequenceMustBeatTheSimpleHit()
        {
            var choice = XelorTelefragTacticalRules.ChooseAttack(
                targetLife: 200,
                directDamageValue: 80d,
                telefragSequenceValue: 120d,
                createsTelefrag: true);

            Assert.Equal(XelorAttackChoice.TelefragSequence, choice);
        }

        [Fact]
        public void Teleportation88RequiresTheMidpointAnchorInsteadOfTheReflectedCell()
        {
            var found = XelorTelefragTacticalRules.TryGetRequiredAnchor(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                sourceX: 4,
                sourceY: 4,
                collisionX: 6,
                collisionY: 4,
                out var anchorX,
                out var anchorY);

            Assert.True(found);
            Assert.Equal(5, anchorX);
            Assert.Equal(4, anchorY);
        }

        [Fact]
        public void Teleportation88RejectsAnEnemyWithoutAnExactMidpointAnchor()
        {
            Assert.False(XelorTelefragTacticalRules.TryGetRequiredAnchor(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                sourceX: 4,
                sourceY: 4,
                collisionX: 5,
                collisionY: 4,
                out _,
                out _));
        }

        [Fact]
        public void SequenceCandidateDoesNotRequestAMoveWhenItsSourceIsTheCurrentCell()
        {
            var current = new Cell(9) { Id = 120 };

            Assert.Null(XelorTelefragTacticalRules.NormalizeMoveCell(current, current));
        }

        [Fact]
        public void AConsumedMovementCanContinueHereButCannotStartAnotherAngle()
        {
            var current = new Cell(9) { Id = 120 };
            var anotherAngle = new Cell(9) { Id = 121 };

            Assert.True(XelorTelefragTacticalRules.CanUseProjectedSource(
                current,
                current,
                canPlanMovement: false));
            Assert.False(XelorTelefragTacticalRules.CanUseProjectedSource(
                current,
                anotherAngle,
                canPlanMovement: false));
        }

        [Fact]
        public void ProjectedCompliceCandidateCarriesTheAngleAndTheCompleteChain()
        {
            var currentCell = new Cell(9) { Id = 120 };
            var projectedSourceCell = new Cell(9) { Id = 121 };
            var collisionTarget = CreateActor(30, 6, 4);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13287,
                ApCost = 2
            };

            XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                candidate,
                currentCell,
                projectedSourceCell,
                collisionTarget,
                sequenceValue: 45d,
                setupSpellId: 13249,
                setupApCost: 2,
                consumer: new XelorTelefragConsumerOption(
                    spellId: 13244,
                    apCost: 3,
                    value: 45d,
                    consumesTelefrag: true,
                    isLearned: true,
                    isLegal: true),
                includesComplice: true);

            Assert.Same(projectedSourceCell, candidate.MoveCell);
            Assert.Equal(collisionTarget.Cell.Id, candidate.ExpectedTargetCellId);
            Assert.True(candidate.MechanicPayoffEvaluated);
            Assert.Equal(13249, candidate.PlannedSetupSpellId);
            Assert.Equal(2, candidate.PlannedSetupApCost);
            Assert.Equal(13244, candidate.PlannedFollowUpSpellId);
            Assert.Equal(3, candidate.PlannedFollowUpApCost);
            Assert.True(candidate.PlannedFollowUpConsumesTelefrag);
            Assert.Equal(2, candidate.PlannedApReward);
            Assert.Equal(3, candidate.ReservedAp);
        }

        [Fact]
        public void VerifiedFrappeSetupMayCrossTheElementGuardOnlyForItsCompleteChain()
        {
            var cell = new Cell(9) { Id = 121 };
            var candidate = new AdventurerCandidate
            {
                SpellId = 13252,
                ApCost = 3
            };

            XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                candidate,
                cell,
                cell,
                CreateActor(30, 6, 4),
                sequenceValue: 45d,
                setupSpellId: 13252,
                setupApCost: 3,
                consumer: new XelorTelefragConsumerOption(
                    spellId: 13244,
                    apCost: 3,
                    value: 45d,
                    consumesTelefrag: true,
                    isLearned: true,
                    isLegal: true),
                includesComplice: false);

            Assert.True(candidate.AllowOffDominantElement);
        }

        [Fact]
        public void RuntimeCastKeepsTheVerifiedCompliceChainMetadata()
        {
            var castCell = new Cell(9) { Id = 188 };
            var verified = new AdventurerCandidate
            {
                SpellId = 13287,
                CastCell = castCell,
                MechanicPayoffEvaluated = true,
                PlannedSetupSpellId = 13249,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpConsumesTelefrag = true
            };
            var generated = new AdventurerCandidate
            {
                SpellId = 13287,
                CastCell = castCell
            };

            var selected = AdventurerActions.SelectRuntimeRegistryCandidate(
                verified,
                generated,
                castCell);

            Assert.Same(verified, selected);
            Assert.True(selected.PlannedFollowUpConsumesTelefrag);
        }

        [Theory]
        [InlineData(120d, 100d, true, XelorAttackChoice.TelefragSequence)]
        [InlineData(80d, 140d, false, XelorAttackChoice.DirectDamage)]
        public void DirectDamageIsUsedOnlyWhenNoTelefragCanBeCreated(
            double directValue,
            double sequenceValue,
            bool createsTelefrag,
            XelorAttackChoice expected)
        {
            Assert.Equal(
                expected,
                XelorTelefragTacticalRules.ChooseAttack(
                    targetLife: 300,
                    directDamageValue: directValue,
                    telefragSequenceValue: sequenceValue,
                    createsTelefrag: createsTelefrag));
        }

        [Fact]
        public void CompleteTelefragSequenceBeatsTheBestSimpleTurnWhenItIsExecutableAndMoreUseful()
        {
            var decision = XelorTelefragTacticalRules.EvaluateSequence(
                new XelorTelefragSequenceSnapshot(
                    availableAp: 6,
                    compliceApCost: 2,
                    teleportationApCost: 2,
                    telefragRewardAp: 2,
                    consumerSpellId: 13244,
                    consumerApCost: 3,
                    sequenceValue: 45d,
                    bestSimpleTurnValue: 34d,
                    bestSimpleTurnIsLethal: false,
                    exactGeometry: true,
                    consumerIsLearned: true,
                    consumerIsLegal: true));

            Assert.True(decision.UseSequence);
        }

        [Fact]
        public void CompleteTelefragSequenceAlsoBeatsALethalSimpleTurn()
        {
            var decision = XelorTelefragTacticalRules.EvaluateSequence(
                new XelorTelefragSequenceSnapshot(
                    availableAp: 6,
                    compliceApCost: 2,
                    teleportationApCost: 2,
                    telefragRewardAp: 2,
                    consumerSpellId: 13244,
                    consumerApCost: 3,
                    sequenceValue: 45d,
                    bestSimpleTurnValue: 500d,
                    bestSimpleTurnIsLethal: true,
                    exactGeometry: true,
                    consumerIsLearned: true,
                    consumerIsLegal: true));

            Assert.True(decision.UseSequence);
        }

        [Fact]
        public void Seed59BlockedFrappeLineCannotStageComplice()
        {
            var decision = XelorTelefragTacticalRules.EvaluateSequence(
                new XelorTelefragSequenceSnapshot(
                    availableAp: 11,
                    compliceApCost: 2,
                    teleportationApCost: 3,
                    telefragRewardAp: 2,
                    consumerSpellId: 13244,
                    consumerApCost: 3,
                    sequenceValue: 500d,
                    bestSimpleTurnValue: 100d,
                    bestSimpleTurnIsLethal: false,
                    exactGeometry: true,
                    consumerIsLearned: true,
                    consumerIsLegal: true,
                    setupIsLegal: false));

            Assert.False(decision.UseSequence);
        }

        [Fact]
        public void ExecutableTelefragSequenceBeatsTheSimpleTurnEvenWhenSimpleLooksStronger()
        {
            var proposal = new AdventurerCandidate
            {
                SpellId = 13287,
                ApCost = 2,
                ReservedAp = 3,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                ExpectedPayoff = 30d,
                MechanicPayoffEvaluated = true
            };
            var simpleHit = new AdventurerCandidate
            {
                SpellId = 13242,
                IsDamage = true,
                EstimatedDamage = 34,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                Priority = AdventurerCandidatePriority.StrongImmediate
            };
            var simplePlan = new AdventurerTurnPlan(
                null,
                new[] { simpleHit },
                plannedApCost: 4,
                plannedMpCost: 0,
                score: 246d,
                estimatedDamage: 34d);

            Assert.True(new XelorTelefragAdvisor().ShouldUseWholeTurnProposal(
                proposal,
                simplePlan));
        }

        [Fact]
        public void SelectPayoffPrefersDominantConsumerBeforeAirBooster()
        {
            var selected = XelorTelefragTacticalRules.SelectPayoff(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13254,
                        apCost: 3,
                        value: 120d,
                        consumesTelefrag: false,
                        isLearned: true,
                        isLegal: true),
                    new XelorTelefragConsumerOption(
                        spellId: 13244,
                        apCost: 3,
                        value: 40d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 6,
                dominantSpellIds: new HashSet<int> { 13244 });

            Assert.NotNull(selected);
            Assert.Equal(13244, selected.SpellId);
        }

        [Fact]
        public void SelectPayoffUsesFletrissementWhenNoDominantConsumerExists()
        {
            var selected = XelorTelefragTacticalRules.SelectPayoff(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13254,
                        apCost: 3,
                        value: 120d,
                        consumesTelefrag: false,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 6,
                dominantSpellIds: new HashSet<int> { 13254 });

            Assert.NotNull(selected);
            Assert.Equal(13254, selected.SpellId);
            Assert.False(selected.ConsumesTelefrag);
        }

        [Fact]
        public void TenApAffordsTwoTelefragCyclesAfterTheFirstComplice()
        {
            var cycles = XelorTelefragTacticalRules.EstimateAffordableTelefragCycles(
                availableAp: 10,
                compliceApCost: 2,
                setupApCost: 3,
                payoffApCost: 3);

            Assert.Equal(2, cycles);
        }

        [Fact]
        public void FirstTelefragCycleCostsCompliceSetupPayoffMinusReward()
        {
            var cycles = XelorTelefragTacticalRules.EstimateAffordableTelefragCycles(
                availableAp: 6,
                compliceApCost: 2,
                setupApCost: 3,
                payoffApCost: 3);

            Assert.Equal(1, cycles);
        }

        [Fact]
        public void GelureIsMarkedAsRollbackGeneratorForEveryElement()
        {
            Assert.True(XelorTelefragTacticalRules.IsRollbackGenerator(13245));
            Assert.False(XelorTelefragTacticalRules.UsesAnchorPivot(13245));
        }

        [Fact]
        public void EngrenagePointCenteredGeometryIsNotProjectedAsCasterSymmetry()
        {
            Assert.True(XelorTelefragTacticalRules.HasExactProjectedGeometry(13252));
            Assert.False(XelorTelefragTacticalRules.HasExactProjectedGeometry(13299));
        }

        [Fact]
        public void PenduleUsesTheSameAnchorTeleportModeAsTeleportation()
        {
            Assert.Equal(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                XelorTelefragTacticalRules.GetSymmetricMode(13294));
        }

        [Fact]
        public void OffElementConsumerRemainsBlockedEvenWhenLegal()
        {
            var selected = XelorTelefragTacticalRules.SelectPayoff(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13253,
                        apCost: 5,
                        value: 200d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 6,
                dominantSpellIds: new HashSet<int> { 13244 });

            Assert.Null(selected);
        }

        [Fact]
        public void SequenceSelectsALearnedLegalTelefragConsumerFromConcreteEffects()
        {
            var selected = XelorTelefragTacticalRules.SelectConsumer(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13245,
                        apCost: 2,
                        value: 90d,
                        consumesTelefrag: false,
                        isLearned: true,
                        isLegal: true),
                    new XelorTelefragConsumerOption(
                        spellId: 13244,
                        apCost: 3,
                        value: 40d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 3);

            Assert.NotNull(selected);
            Assert.Equal(13244, selected.SpellId);
        }

        [Fact]
        public void SequenceSelectsTheDominantConsumerAheadOfAHigherValueOffElementConsumer()
        {
            var selected = XelorTelefragTacticalRules.SelectConsumer(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13253,
                        apCost: 5,
                        value: 200d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true),
                    new XelorTelefragConsumerOption(
                        spellId: 13244,
                        apCost: 3,
                        value: 40d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 6,
                dominantSpellIds: new HashSet<int> { 13244 });

            Assert.NotNull(selected);
            Assert.Equal(13244, selected.SpellId);
        }

        [Fact]
        public void SequenceDoesNotUseAnOffElementConsumerWhenNoDominantConsumerIsLegal()
        {
            var selected = XelorTelefragTacticalRules.SelectConsumer(
                new[]
                {
                    new XelorTelefragConsumerOption(
                        spellId: 13253,
                        apCost: 5,
                        value: 200d,
                        consumesTelefrag: true,
                        isLearned: true,
                        isLegal: true)
                },
                availableAp: 6,
                dominantSpellIds: new HashSet<int> { 13244 });

            Assert.Null(selected);
        }

        [Fact]
        public void SynchroIsNeverAllowedInTheAutomaticXelorCycle()
        {
            Assert.True(XelorTelefragTacticalRules.IsAutomaticSpellForbidden(13247));
            Assert.False(XelorTelefragTacticalRules.IsAutomaticSpellForbidden(13244));
        }

        [Fact]
        public void AiguilleIsAPayoffButNotATelefragConsumer()
        {
            Assert.False(XelorAdventurerPolicy.IsTelefragConsumer(new AdventurerCandidate
            {
                SpellId = 13244
            }));
            Assert.True(XelorAdventurerPolicy.IsTelefragConsumer(new AdventurerCandidate
            {
                SpellId = 13261
            }));
        }

        [Fact]
        public void StructuredSequenceUsesOnlyRootTelefragConsumers()
        {
            Assert.False(XelorTelefragTacticalRules.IsRootTelefragConsumer(13244));
            Assert.True(XelorTelefragTacticalRules.IsRootTelefragConsumer(13248));
            Assert.True(XelorTelefragTacticalRules.IsRootTelefragConsumer(13259));
            Assert.True(XelorTelefragTacticalRules.IsRootTelefragConsumer(13261));
        }

        [Theory]
        [InlineData(13261, true, true)]
        [InlineData(13254, false, true)]
        [InlineData(13244, false, false)]
        public void RecordedTelefragPayoffKeepsTheAirBoosterExplicit(
            int spellId,
            bool consumesTelefrag,
            bool expected)
        {
            Assert.Equal(
                expected,
                XelorTelefragTacticalRules.IsRecordedTelefragPayoff(
                    spellId,
                    consumesTelefrag));
        }

        [Fact]
        public void LiveTelefragProvesOnlyARealRootConsumerOutcome()
        {
            var target = CreateActor(30, 6, 4);
            target.NeedTelefragState = true;

            Assert.False(XelorTelefragTacticalRules.HasLiveRootConsumerOutcome(13244, target));
            Assert.True(XelorTelefragTacticalRules.HasLiveRootConsumerOutcome(13261, target));
        }

        [Fact]
        public void ContractMeaningfulOverrideRequiresLegalEnemyRootConsumerOnLiveTelefrag()
        {
            var target = CreateActor(30, 6, 4);
            target.NeedTelefragState = true;

            Assert.True(AdventurerContractOutcomeEvaluator.HasVerifiedXelorRootConsumerOutcome(
                PlayableBreedEnum.Xelor,
                13261,
                applicabilityIsLegal: true,
                hasEnemyTarget: true,
                target));
            Assert.False(AdventurerContractOutcomeEvaluator.HasVerifiedXelorRootConsumerOutcome(
                PlayableBreedEnum.Xelor,
                13244,
                applicabilityIsLegal: true,
                hasEnemyTarget: true,
                target));
            Assert.False(AdventurerContractOutcomeEvaluator.HasVerifiedXelorRootConsumerOutcome(
                PlayableBreedEnum.Xelor,
                13261,
                applicabilityIsLegal: false,
                hasEnemyTarget: true,
                target));
            Assert.False(AdventurerContractOutcomeEvaluator.HasVerifiedXelorRootConsumerOutcome(
                PlayableBreedEnum.Xelor,
                13261,
                applicabilityIsLegal: true,
                hasEnemyTarget: false,
                target));
        }

        [Fact]
        public void ATriggeredSubSpellCanProveThatAiguilleConsumesTelefrag()
        {
            var semantic = new SpellSemantic();
            semantic.SubSpells.Add(new SubSpellSemantic
            {
                Spell = new SpellSemantic
                {
                    Capabilities = SpellCapability.ConsumesTelefrag
                }
            });

            Assert.True(XelorTelefragTacticalRules.ConsumesTelefrag(semantic));
        }

        [Fact]
        public void SequenceValueContainsOnlyConcreteSetupAndConsumerEffects()
        {
            Assert.Equal(
                40d,
                XelorTelefragTacticalRules.CalculateSequenceValue(
                    setupValue: 0d,
                    consumerValue: 40d));
        }

        [Fact]
        public void AiguilleApRemovalUsesOnlyTheEffectMatchingTheProjectedTelefragState()
        {
            var contract = new SpellLevelMechanicalContract();
            contract.NormalEffects.Add(ApRemovalEffect(1, TargetPredicateKind.NotHasState, 251));
            contract.NormalEffects.Add(ApRemovalEffect(3, TargetPredicateKind.HasState, 251));

            var normalRemoval = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalAmount(
                contract,
                new int[0]);
            var telefragRemoval = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalAmount(
                contract,
                new[] { 251 });

            Assert.Equal(1, normalRemoval);
            Assert.Equal(3, telefragRemoval);
        }

        [Fact]
        public void ConcreteApRemovalMakesTheMinusSixtyFireChainBeatTheCompleteSimpleTurn()
        {
            var aiguille = new SpellLevelMechanicalContract();
            aiguille.NormalEffects.Add(ApRemovalEffect(1, TargetPredicateKind.NotHasState, 251));
            aiguille.NormalEffects.Add(ApRemovalEffect(3, TargetPredicateKind.HasState, 251));
            var ralentissement = new SpellLevelMechanicalContract();
            ralentissement.NormalEffects.Add(ApRemovalEffect(1, TargetPredicateKind.NotHasState, 251));
            ralentissement.NormalEffects.Add(ApRemovalEffect(2, TargetPredicateKind.HasState, 251));

            var simpleControl = 2d * AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                ralentissement,
                new int[0],
                targetDamagePerAp: 30d);
            var sequenceControl = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                aiguille,
                new[] { 251 },
                targetDamagePerAp: 30d);
            var plannedSimpleValue = AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                estimatedDamage: 34d,
                concreteUtility: simpleControl);
            var completeSimpleTurn = XelorTelefragTacticalRules.CalculateCompleteTurnValue(
                plannedSimpleValue,
                remainingAp: 2,
                new[]
                {
                    new XelorResidualActionValue(
                        spellId: 13245,
                        apCost: 2,
                        tacticalValue: 8d,
                        remainingCasts: 1)
                });
            var telefragSequence = AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                estimatedDamage: 34d,
                concreteUtility: sequenceControl);

            Assert.Equal(102d, completeSimpleTurn);
            Assert.Equal(124d, telefragSequence);
            Assert.True(telefragSequence > completeSimpleTurn);
        }

        [Theory]
        [InlineData(false, false, true, XelorTelefragSequenceStep.Complice)]
        [InlineData(true, false, true, XelorTelefragSequenceStep.Teleportation)]
        [InlineData(true, true, true, XelorTelefragSequenceStep.Consumer)]
        public void ReplansKeepTheCompleteCompliceTeleportationConsumerOrder(
            bool hasComplice,
            bool targetIsTelefragged,
            bool hasConsumer,
            XelorTelefragSequenceStep expected)
        {
            Assert.Equal(
                expected,
                XelorTelefragTacticalRules.GetNextSequenceStep(
                    hasComplice,
                    targetIsTelefragged,
                    hasConsumer));
        }

        private static CompanionActor CreateActor(int id, int x, int y)
        {
            var actor = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            actor.FighterId = id;
            actor.CompanionStats = new StatsFields(actor);
            actor.CompanionStats.Fields.Add(
                PlayerFields.Vitality,
                new StatsData(actor, PlayerFields.Vitality, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.Health,
                new StatsHealth(actor, 1000, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.AP,
                new StatsAP(actor, 6));
            actor.CompanionStats.Fields.Add(
                PlayerFields.MP,
                new StatsMP(actor, 3));
            typeof(CompanionActor)
                .GetProperty("Position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(
                    actor,
                    new ObjectPosition(null, new Cell(9) { Id = new MapPoint(x, y).CellId }),
                    null);
            return actor;
        }

        private static SpellEffectContract ApRemovalEffect(
            int amount,
            TargetPredicateKind predicateKind,
            int stateId)
        {
            return new SpellEffectContract
            {
                RawEffectId = (int)EffectsEnum.Effect_SubAP_Roll,
                DiceNum = amount,
                DiceFace = amount,
                TargetPredicate = new TargetPredicateNode
                {
                    Kind = predicateKind,
                    Value = stateId.ToString()
                }
            };
        }

        private static void SetContextProperty(AdventurerContext context, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }
    }
}

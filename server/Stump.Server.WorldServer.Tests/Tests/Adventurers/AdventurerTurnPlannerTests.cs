using System.Linq;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTurnPlannerTests
    {
        [Fact]
        public void Execute_RejectsAdvisorOffElementDamageWhenDominantDamageIsCastable()
        {
            var airDamage = DamageFacts(161, ElementType.Air);
            var waterDamage = DamageFacts(167, ElementType.Water);
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Air),
                new[] { 161, 167 },
                new[] { 161, 167 },
                spellFacts: new[] { airDamage, waterDamage });

            Assert.False(actions.Execute(new AdventurerCandidate
            {
                SpellId = 167,
                IsDamage = true,
                Semantic = waterDamage.Semantic
            }));
            Assert.Equal(
                AdventurerActionExecutionResult.PolicyRejected,
                actions.LastExecutionResult);
        }

        [Fact]
        public void Execute_ReportsRuntimeRejectionWhenCastabilityFails()
        {
            var waterDamage = DamageFacts(167, ElementType.Water);
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Air),
                new[] { 167 },
                new int[0],
                spellFacts: new[] { waterDamage });

            Assert.False(actions.Execute(new AdventurerCandidate
            {
                SpellId = 167,
                IsDamage = true,
                AllowOffDominantElement = true,
                Semantic = waterDamage.Semantic
            }));
            Assert.Equal(
                AdventurerActionExecutionResult.RuntimeRejected,
                actions.LastExecutionResult);
        }

        [Fact]
        public void Execute_RejectsNonLethalOffElementDamageWhenNoDominantDamageIsReachable()
        {
            var airDamage = DamageFacts(161, ElementType.Air);
            var waterDamage = DamageFacts(167, ElementType.Water);
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Air),
                new[] { 161, 167 },
                new[] { 167 },
                spellFacts: new[] { airDamage, waterDamage });

            Assert.False(actions.Execute(new AdventurerCandidate
            {
                SpellId = 167,
                IsDamage = true,
                Semantic = waterDamage.Semantic
            }));
        }

        [Fact]
        public void Execute_AllowsExplicitTacticalOffElementDamage()
        {
            var airDamage = DamageFacts(161, ElementType.Air);
            var waterDamage = DamageFacts(167, ElementType.Water);
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Air),
                new[] { 161, 167 },
                new[] { 161, 167 },
                spellFacts: new[] { airDamage, waterDamage });

            Assert.True(actions.Execute(new AdventurerCandidate
            {
                SpellId = 167,
                IsDamage = true,
                AllowOffDominantElement = true,
                Semantic = waterDamage.Semantic
            }));
        }

        [Fact]
        public void RoublardBombWallOffElementCandidate_PassesPlannerAndExecutorGate()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Roublard,
                AdventurerElement.Air);
            var airDamage = DamageFacts(998, ElementType.Air);
            var waterMechanic = DamageFacts(999, ElementType.Water);
            var dominantCandidate = new AdventurerCandidate
            {
                SpellId = 998,
                IsDamage = true,
                TargetId = 1,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                EstimatedDamage = 40,
                ApCost = 3,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                Semantic = airDamage.Semantic
            };
            var mechanicCandidate = new AdventurerCandidate
            {
                SpellId = 999,
                IsDamage = true,
                TargetId = 1,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                EstimatedDamage = 40,
                ApCost = 3,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                MechanicPayoffEvaluated = true,
                MechanicPayoffScore = 100,
                MechanicPriority = AdventurerCandidatePriority.BombWall,
                Semantic = waterMechanic.Semantic
            };

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.RangedDamage,
                new[] { dominantCandidate, mechanicCandidate });
            var actions = new AdventurerActions(
                context,
                new[] { 998, 999 },
                new[] { 998, 999 },
                spellFacts: new[] { airDamage, waterMechanic });

            Assert.Contains(mechanicCandidate, ranked);
            Assert.True(actions.Execute(mechanicCandidate));
        }

        [Fact]
        public void TryCastDamage_UsesTheSharedCandidateExecutionRules()
        {
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Earth),
                new[] { 13261 },
                new[] { 13261 });

            Assert.False(actions.TryCastDamage(13261, null, "shared damage path"));
        }

        private static AdventurerSpellFacts DamageFacts(int spellId, ElementType element)
        {
            var semantic = new SpellSemantic { MaxCastPerTurn = 2 };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = 40,
                Max = 40
            });
            return new AdventurerSpellFacts(spellId, null, semantic);
        }

        [Fact]
        public void TryCastDamage_ExecutesAnAllowedDamageCandidateOnce()
        {
            var actions = new AdventurerActions(
                AdventurerContext.CreateTest(PlayableBreedEnum.Iop, AdventurerElement.Earth),
                new[] { 10 },
                new[] { 10 });

            Assert.True(actions.TryCastDamage(10, null, "shared damage path"));
        }

        [Fact]
        public void BuildPlan_ChoosesOneMovementAndTheBestCompleteActionSequence()
        {
            var left = new Cell(9) { Id = 120 };
            var right = new Cell(9) { Id = 130 };
            var candidates = new[]
            {
                Candidate(10, 2, 45d, left, 2, isSetup: true),
                Candidate(20, 4, 80d, left, 2),
                Candidate(30, 3, 70d, right, 2),
                Candidate(40, 3, 35d, right, 2)
            };

            var plan = new AdventurerTurnPlanner().BuildPlan(candidates, 6, 3);

            Assert.NotNull(plan);
            Assert.Equal((short)120, plan.MoveCell.Id);
            Assert.Equal(new[] { 10, 20 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(6, plan.PlannedApCost);
            Assert.Equal(2, plan.PlannedMpCost);
        }

        [Fact]
        public void BuildPlan_ExecutesTheSummonChargeBeforeTheInvocation()
        {
            var charge = Candidate(14028, 1, 100d, null, 0, isSetup: false);
            charge.IsBuff = true;
            charge.IsSummonChargeSetup = true;
            var summon = Candidate(13998, 2, 50d, null, 0);
            summon.IsSummon = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { summon, charge },
                3,
                0);

            Assert.NotNull(plan);
            Assert.Equal(new[] { 14028, 13998 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void ExecutePlan_StopsAtTheFirstDivergenceWithoutFallback()
        {
            var moveCell = new Cell(9) { Id = 120 };
            var actions = new[]
            {
                Candidate(10, 2, 30d, moveCell, 2),
                Candidate(20, 2, 20d, moveCell, 2),
                Candidate(30, 2, 10d, moveCell, 2)
            };
            var plan = new AdventurerTurnPlan(moveCell, actions, 6, 2, 60d, shouldPositionAtEnd: true);
            var attempted = new List<int>();
            var positioningCalls = 0;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => cell.Id == 120,
                candidate =>
                {
                    attempted.Add(candidate.SpellId);
                    return candidate.SpellId != 20;
                },
                () =>
                {
                    positioningCalls++;
                    return true;
                });

            Assert.True(result.ReplanRequired);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Equal(new[] { 10, 20 }, attempted);
            Assert.Equal(0, positioningCalls);
        }

        [Fact]
        public void ExecutePlan_ReplansImmediatelyAfterSummonWithoutMovement()
        {
            var summonCell = new Cell(9) { Id = 120 };
            var firstSummon = Candidate(34, 3, 40d, null, 0);
            firstSummon.IsSummon = true;
            firstSummon.CastCell = summonCell;
            var secondSummon = Candidate(38, 4, 35d, null, 0);
            secondSummon.IsSummon = true;
            secondSummon.CastCell = summonCell;
            var plan = new AdventurerTurnPlan(
                null,
                new[] { firstSummon, secondSummon },
                7,
                0,
                75d);
            var attempted = new List<int>();

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate =>
                {
                    attempted.Add(candidate.SpellId);
                    return true;
                });

            Assert.True(result.ReplanRequired);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Equal(new[] { 34 }, attempted);
            Assert.Equal("summon changed the board", result.Reason);
        }

        [Fact]
        public void ExecutePlan_RebasesBoundActionAfterPartialMovement()
        {
            var plannedCell = new Cell(9) { Id = 120 };
            var actualCell = new Cell(9) { Id = 115 };
            var action = Candidate(10, 2, 30d, plannedCell, 2);
            var plan = new AdventurerTurnPlan(plannedCell, new[] { action }, 2, 2, 30d);
            var moveCalls = 0;
            var castCellId = (short)-1;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell =>
                {
                    moveCalls++;
                    return true;
                },
                candidate =>
                {
                    castCellId = candidate.MoveCell.Id;
                    return true;
                },
                canExecute: candidate => candidate.MoveCell.Id == actualCell.Id,
                afterMovement: candidate =>
                {
                    candidate.MoveCell = actualCell;
                    candidate.MovementCost = 0;
                });

            Assert.Equal(1, moveCalls);
            Assert.Equal(actualCell.Id, castCellId);
            Assert.Equal(1, result.ExecutedActionCount);
        }

        [Fact]
        public void ExecutePlan_PositionsOnlyAfterEveryActionSucceeded()
        {
            var action = Candidate(10, 2, 30d, null, 0);
            var plan = new AdventurerTurnPlan(null, new[] { action }, 2, 0, 30d, shouldPositionAtEnd: true);
            var positioningCalls = 0;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate => true,
                () =>
                {
                    positioningCalls++;
                    return true;
                });

            Assert.False(result.ReplanRequired);
            Assert.Equal(1, positioningCalls);
        }

        [Fact]
        public void ExecutePlan_PositionsAfterARegularSuccessfulActionPlan()
        {
            var action = Candidate(10, 2, 30d, null, 0);
            var plan = new AdventurerTurnPlan(null, new[] { action }, 2, 0, 30d);
            var positioningCalls = 0;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate => true,
                () =>
                {
                    positioningCalls++;
                    return true;
                });

            Assert.False(result.ReplanRequired);
            Assert.True(result.Moved);
            Assert.True(result.Positioned);
            Assert.Equal(1, positioningCalls);
        }

        [Fact]
        public void ExecutePlan_ReplansAfterPositionOnlyPositioning()
        {
            var plan = new AdventurerTurnPlan(null, new AdventurerCandidate[0], 0, 0, 0d, shouldPositionAtEnd: true);

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate => true,
                () => true);

            Assert.True(result.ReplanRequired);
            Assert.Equal(0, result.ExecutedActionCount);
        }

        [Theory]
        [InlineData(false, true, true)]
        [InlineData(false, false, false)]
        [InlineData(true, true, false)]
        public void PositionOnlyPlanningStopsAfterOneSuccessfulPositioning(
            bool planHasActions,
            bool positioned,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldStopAfterPositionOnlyMove(planHasActions, positioned));
        }

        [Fact]
        public void PositionOnlyPlanningRebuildsWhenTheMoveMakesADirectAttackLegal()
        {
            Assert.False(BreedRotationBook.ShouldStopAfterPositionOnlyMove(
                planHasActions: false,
                positioned: true,
                hasCurrentCellDirectDamage: true));
        }

        [Fact]
        public void RequiredMoveAttackIsKeptWhenNoImmediateDamageExists()
        {
            var candidate = new AdventurerCandidate
            {
                IsDamage = true,
                EstimatedDamage = 100,
                ApCost = 3,
                MovementCost = 3
            };

            Assert.True(AdventurerPlanner.ShouldPromoteRequiredMoveAttack(candidate, false));
            Assert.False(AdventurerPlanner.ShouldPromoteRequiredMoveAttack(candidate, true));

            candidate.IsSetup = true;
            Assert.False(AdventurerPlanner.ShouldPromoteRequiredMoveAttack(candidate, false));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        [InlineData(3, true)]
        public void EndTurnPositioningSkipsRepeatedAttempts(int attempts, bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldSkipRepeatedEndTurnPositioning(attempts));
        }

        [Fact]
        public void ExecutePlan_DoesNotAttemptTheNextActionWhenItsTargetBecameInvalid()
        {
            var first = Candidate(183, 3, 50d, null, 0);
            var second = Candidate(183, 3, 50d, null, 0);
            var plan = new AdventurerTurnPlan(null, new[] { first, second }, 6, 0, 100d);
            var attempted = new List<int>();
            var targetAlive = true;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate =>
                {
                    attempted.Add(candidate.SpellId);
                    targetAlive = false;
                    return true;
                },
                null,
                candidate => targetAlive);

            Assert.True(result.ReplanRequired);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Single(attempted);
        }

        [Fact]
        public void ExecutePlan_DoesNotAttemptTheNextActionWhenItsSpellBecameForbidden()
        {
            var first = Candidate(183, 3, 50d, null, 0);
            var second = Candidate(183, 3, 50d, null, 0);
            var plan = new AdventurerTurnPlan(null, new[] { first, second }, 6, 0, 100d);
            var attempted = new List<int>();
            var spellCanStillBeCast = true;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                candidate =>
                {
                    attempted.Add(candidate.SpellId);
                    spellCanStillBeCast = false;
                    return true;
                },
                null,
                candidate => spellCanStillBeCast);

            Assert.True(result.ReplanRequired);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Single(attempted);
        }

        [Fact]
        public void ExecutePlan_ValidatesSpellLessMovementBeforeMoving()
        {
            var moveCell = new Cell(9) { Id = 140 };
            var movement = Candidate(0, 0, 40d, moveCell, 2, isSetup: true);
            movement.IsMovement = true;
            var plan = new AdventurerTurnPlan(moveCell, new[] { movement }, 0, 2, 40d);
            var moveCalls = 0;

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell =>
                {
                    moveCalls++;
                    return true;
                },
                candidate => true,
                null,
                candidate => false);

            Assert.True(result.ReplanRequired);
            Assert.Equal(AdventurerTurnPlanExecutionOutcome.RuntimeRejected, result.Outcome);
            Assert.False(result.Moved);
            Assert.Equal(0, moveCalls);
        }

        [Fact]
        public void EmergencyMovementPlanPreservesVerifiedTacklePermission()
        {
            var moveCell = new Cell(9) { Id = 203 };
            var movement = Candidate(0, 0, 100d, moveCell, 6, isSetup: true);
            movement.IsMovement = true;
            movement.AllowUnsafeActionMove = true;
            var plan = new AdventurerTurnPlan(moveCell, new[] { movement }, 0, 6, 100d);

            Assert.True(plan.AllowUnsafeMovement);
        }

        [Theory]
        [InlineData(true, 320, false, true)]
        [InlineData(false, 320, false, false)]
        [InlineData(true, 321, false, false)]
        [InlineData(true, 320, true, false)]
        public void SpellLessMovementTargetSnapshot_RequiresLiveUnchangedAllowedTarget(
            bool targetAlive,
            short liveTargetCellId,
            bool targetHasForbiddenState,
            bool expected)
        {
            var movement = new AdventurerCandidate
            {
                SpellId = 0,
                IsMovement = true,
                ExpectedTargetCellId = 320,
                ForbiddenTargetStateId = 516
            };

            Assert.Equal(
                expected,
                AdventurerTurnPlanExecutor.IsSpellLessMovementTargetCurrent(
                    movement,
                    targetAlive,
                    liveTargetCellId,
                    targetHasForbiddenState));
        }

        [Fact]
        public void ExecutePlan_RunsCurrentCellSetupThenMovesOnceBeforeAttacking()
        {
            var moveCell = new Cell(9) { Id = 140 };
            var setup = Candidate(80, 1, 140d, null, 0, isSetup: true);
            var damage = Candidate(81, 4, 90d, moveCell, 2);
            damage.IsDamage = true;
            var plan = new AdventurerTurnPlan(moveCell, new[] { setup, damage }, 5, 2, 130d);
            var events = new List<string>();

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell =>
                {
                    events.Add("move:" + cell.Id);
                    return true;
                },
                candidate =>
                {
                    events.Add("cast:" + candidate.SpellId);
                    return true;
                });

            Assert.False(result.ReplanRequired);
            Assert.Equal(new[] { "cast:80", "move:140", "cast:81" }, events);
            Assert.Equal(2, result.ExecutedActionCount);
            Assert.True(result.Moved);
        }

        [Fact]
        public void ExecutePlan_ReplansAfterCurrentCellSummonBeforePreplannedMove()
        {
            var moveCell = new Cell(9) { Id = 140 };
            var summon = Candidate(80, 4, 140d, null, 0, isSetup: true);
            summon.IsSummon = true;
            var damage = Candidate(81, 4, 90d, moveCell, 2);
            damage.IsDamage = true;
            var plan = new AdventurerTurnPlan(moveCell, new[] { summon, damage }, 8, 2, 230d);
            var events = new List<string>();

            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell =>
                {
                    events.Add("move:" + cell.Id);
                    return true;
                },
                candidate =>
                {
                    events.Add("cast:" + candidate.SpellId);
                    return true;
                });

            Assert.True(result.ReplanRequired);
            Assert.False(result.Moved);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Equal(new[] { "cast:80" }, events);
        }

        [Fact]
        public void BuildPlan_RepeatsDamageOnlyUpToTheSpellTurnLimit()
        {
            var candidate = Candidate(50, 2, 30d, null, 0);
            candidate.IsDamage = true;
            candidate.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { candidate }, 6, 3);

            Assert.Equal(new[] { 50, 50 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(4, plan.PlannedApCost);
        }

        [Theory]
        [InlineData(6, 3, 8)]
        [InlineData(2, 0, 3)]
        public void ReplanBudgetLeavesRoomForAPlanAfterRepositioning(int startAp, int startMp, int expected)
        {
            Assert.Equal(expected, BreedRotationBook.CalculateReplanBudget(startAp, startMp));
        }

        [Fact]
        public void BuildPlan_UsesAllAvailableActionPointsWhenOneApActionsCanRepeat()
        {
            var candidate = Candidate(50, 1, 10d, null, 0);
            candidate.IsDamage = true;

            var planner = new AdventurerTurnPlanner();
            var plan = planner.BuildPlan(new[] { candidate }, 12, 3);

            Assert.Equal(12, plan.Actions.Count);
            Assert.Equal(12, plan.PlannedApCost);
            Assert.True(planner.LastExploredNodeCount <= AdventurerTurnPlanner.MaximumSearchNodes);
        }

        [Fact]
        public void BuildPlan_DoesNotPlanDetonateurTwiceOnTheSameBomb()
        {
            var candidate = Candidate(13432, 1, 1000d, null, 0);
            candidate.IsDamage = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { candidate }, 7, 3);

            Assert.Single(plan.Actions);
            Assert.Equal(13432, plan.Actions[0].SpellId);
        }

        [Fact]
        public void BuildPlan_BoundsLargeRepeatedCandidateSearch()
        {
            var candidates = Enumerable.Range(1, 24)
                .Select(index =>
                {
                    var candidate = Candidate(1000 + index, 1, 100d - index, null, 0);
                    candidate.IsDamage = true;
                    candidate.Semantic = new SpellSemantic { MaxCastPerTurn = 12 };
                    return candidate;
                })
                .ToArray();
            var planner = new AdventurerTurnPlanner();

            var plan = planner.BuildPlan(candidates, 12, 3);

            Assert.NotNull(plan);
            Assert.True(planner.LastExploredNodeCount <= AdventurerTurnPlanner.MaximumSearchNodes);
            Assert.True(planner.LastSearchTruncated);
            Assert.True(plan.SearchTruncated);
        }

        [Fact]
        public void BuildPlan_ReportsCandidatePoolTruncation()
        {
            var candidates = Enumerable.Range(1, 25)
                .Select(index =>
                {
                    var candidate = Candidate(1100 + index, 1, 100d - index, null, 0);
                    candidate.IsDamage = true;
                    candidate.Semantic = new SpellSemantic { MaxCastPerTurn = 1 };
                    return candidate;
                })
                .ToArray();
            var planner = new AdventurerTurnPlanner();

            var plan = planner.BuildPlan(candidates, 1, 0);

            Assert.NotNull(plan);
            Assert.True(planner.LastExploredNodeCount < AdventurerTurnPlanner.MaximumSearchNodes);
            Assert.True(planner.LastSearchTruncated);
            Assert.True(plan.SearchTruncated);
        }

        [Theory]
        [InlineData(47, 7, false)]
        [InlineData(48, 0, true)]
        [InlineData(1, 8, true)]
        public void CandidateGeneration_StopsOnTotalOrPerSpellBudget(
            int generatedCount,
            int generatedForSpell,
            bool expected)
        {
            Assert.Equal(
                expected,
                AdventurerPlanner.ShouldStopCandidateGeneration(
                    generatedCount,
                    generatedForSpell));
        }

        [Fact]
        public void CandidateGeneration_StopsOnSharedTimeBudget()
        {
            Assert.False(AdventurerPlanner.ShouldStopCandidateGeneration(99, 10, 1));
            Assert.True(AdventurerPlanner.ShouldStopCandidateGeneration(100, 10, 1));
        }

        [Fact]
        public void BuildPlan_StopsImmediatelyWhenPlanningBudgetIsExpired()
        {
            var planner = new AdventurerTurnPlanner();

            var plan = planner.BuildPlan(
                new[] { Candidate(10, 2, 40d, null, 0) },
                6,
                3,
                shouldStop: () => true);

            Assert.Null(plan);
            Assert.Equal(0, planner.LastExploredNodeCount);
        }

        [Fact]
        public void CandidateGeneration_PrioritizesDirectDamageBeforeSetup()
        {
            var directDamage = new SpellSemantic
            {
                ApCost = 3,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            directDamage.Damages.Add(new DamageEffectSemantic { Min = 40, Max = 60 });

            var setup = new SpellSemantic
            {
                ApCost = 2,
                Capabilities = SpellCapability.PlacesTrap
            };

            Assert.True(
                AdventurerPlanner.CandidateGenerationPriority(100, directDamage)
                > AdventurerPlanner.CandidateGenerationPriority(101, setup));
        }

        [Fact]
        public void CandidateGeneration_PrioritizesDetonateurBeforeDirectDamage()
        {
            var directDamage = new SpellSemantic
            {
                ApCost = 3,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            directDamage.Damages.Add(new DamageEffectSemantic { Min = 400, Max = 600 });

            var detonateur = new SpellSemantic { ApCost = 1 };

            Assert.True(
                AdventurerPlanner.CandidateGenerationPriority(13432, detonateur)
                > AdventurerPlanner.CandidateGenerationPriority(2806, directDamage));
        }

        [Fact]
        public void CandidateGeneration_PrioritizesRoublardWallControlBeforeDirectDamage()
        {
            var directDamage = new SpellSemantic
            {
                ApCost = 3,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            directDamage.Damages.Add(new DamageEffectSemantic { Min = 400, Max = 600 });

            var wallControl = new SpellSemantic
            {
                ApCost = 2,
                Capabilities = SpellCapability.Pushes
            };

            var directPriority = AdventurerPlanner.CandidateGenerationPriority(2806, directDamage);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13434, wallControl) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13437, wallControl) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13439, wallControl) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13429, wallControl) > directPriority);
        }

        [Fact]
        public void CandidateGeneration_PrioritizesRoublardBombsBeforeDirectDamage()
        {
            var directDamage = new SpellSemantic
            {
                ApCost = 3,
                TargetTypes = SpellTargetType.ENEMY_ALL
            };
            directDamage.Damages.Add(new DamageEffectSemantic { Min = 400, Max = 600 });
            var bomb = new SpellSemantic { ApCost = 3 };
            var detonateur = new SpellSemantic { ApCost = 1 };

            var directPriority = AdventurerPlanner.CandidateGenerationPriority(2806, directDamage);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13444, bomb) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13435, bomb) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13436, bomb) > directPriority);
            Assert.True(AdventurerPlanner.CandidateGenerationPriority(13491, bomb) > directPriority);
            Assert.True(
                AdventurerPlanner.CandidateGenerationPriority(13444, bomb)
                > AdventurerPlanner.CandidateGenerationPriority(13432, detonateur));
        }

        [Fact]
        public void BuildPlan_RoublardBombWallSummonCastsBeforeDirectDamage()
        {
            var bomb = Candidate(2808, 3, 50d, null, 0);
            bomb.IsSummon = true;
            bomb.Priority = AdventurerCandidatePriority.BombWall;
            bomb.MechanicPayoffScore = 450d;
            bomb.CastCell = new Cell(9) { Id = 200 };
            bomb.Semantic = new SpellSemantic { MaxCastPerTurn = 1 };
            var damage = Candidate(2794, 3, 500d, null, 0);
            damage.IsDamage = true;
            damage.EstimatedDamage = 80;
            damage.Priority = AdventurerCandidatePriority.StrongImmediate;
            damage.Semantic = new SpellSemantic { MaxCastPerTurn = 3 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { bomb, damage }, 12, 3);

            Assert.Equal(2808, plan.Actions[0].SpellId);
        }

        [Fact]
        public void CandidateGeneration_DoesNotLetRejectedCellsHideANinthValidCell()
        {
            var candidates = Enumerable.Range(1, 8)
                .Select(index => new AdventurerCandidate
                {
                    SpellId = index,
                    RejectionReason = "invalid cell"
                })
                .Concat(new[] { new AdventurerCandidate { SpellId = 99 } });

            var selected = AdventurerPlanner.LimitCandidatesForSpell(candidates).ToList();

            Assert.Single(selected);
            Assert.Equal(99, selected[0].SpellId);
        }

        [Fact]
        public void BuildPlan_DoesNotRepeatADamageSpellWithCooldown()
        {
            var candidate = Candidate(51, 4, 80d, null, 0);
            candidate.IsDamage = true;
            candidate.Semantic = new SpellSemantic { Cooldown = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { candidate }, 8, 3);

            Assert.Equal(new[] { 51 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(4, plan.PlannedApCost);
        }

        [Fact]
        public void BuildPlan_DoesNotCombineDifferentCandidatesForTheSameCooldownSpell()
        {
            var first = Candidate(72, 2, 80d, null, 0, isSetup: true);
            first.Semantic = new SpellSemantic { Cooldown = 2 };
            first.CastCell = new Cell(9) { Id = 120 };
            var second = Candidate(72, 2, 70d, null, 0, isSetup: true);
            second.Semantic = new SpellSemantic { Cooldown = 2 };
            second.CastCell = new Cell(9) { Id = 121 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { first, second }, 6, 3);

            Assert.Single(plan.Actions);
            Assert.Equal(72, plan.Actions[0].SpellId);
        }

        [Fact]
        public void BuildPlan_EndsTheAtomicSequenceWithAPositionChangingSpell()
        {
            var advance = Candidate(410, 4, 160d, null, 0);
            advance.IsDamage = true;
            advance.Semantic = new SpellSemantic { MaxCastPerTurn = 3 };
            advance.Semantic.Movements.Add(new MovementEffectSemantic
            {
                Type = MovementType.Advance,
                Distance = 4
            });
            var stableDamage = Candidate(158, 2, 80d, null, 0);
            stableDamage.IsDamage = true;
            stableDamage.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { advance, stableDamage }, 8, 3);

            Assert.Equal(new[] { 158, 158, 410 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_CanSetupBeforeMovingForDamage()
        {
            var attackCell = new Cell(9) { Id = 140 };
            var setup = Candidate(80, 1, 140d, null, 0, isSetup: true);
            setup.IsBuff = true;
            var damage = Candidate(81, 4, 90d, attackCell, 2);
            damage.IsDamage = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { setup, damage }, 5, 3);

            Assert.Equal((short)140, plan.MoveCell.Id);
            Assert.True(plan.HasMovement);
            Assert.Equal(new[] { 80, 81 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_EmergencyBeatsAFullDamageSequence()
        {
            var emergency = Candidate(60, 3, 5d, null, 0);
            emergency.Priority = AdventurerCandidatePriority.Emergency;
            var damage = Candidate(70, 2, 500d, null, 0);
            damage.IsDamage = true;
            damage.Semantic = new SpellSemantic { MaxCastPerTurn = 3 };

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { emergency, damage }, 6, 3);

            Assert.Equal(60, plan.Actions[0].SpellId);
        }

        [Fact]
        public void BuildPlan_LethalDamageBeatsWeakEmergencyProtection()
        {
            var emergency = Candidate(60, 3, 5d, null, 0);
            emergency.Priority = AdventurerCandidatePriority.Emergency;
            var lethal = Candidate(70, 3, 120d, null, 0);
            lethal.IsDamage = true;
            lethal.Priority = AdventurerCandidatePriority.Kill;

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { emergency, lethal }, 3, 3);

            Assert.Equal(70, plan.Actions[0].SpellId);
        }

        [Fact]
        public void BuildPlan_UsesTheSameSummonSpellOnlyOnce()
        {
            var firstCell = new Cell(9) { Id = 120 };
            var secondCell = new Cell(9) { Id = 121 };
            var first = Candidate(129, 3, 1000d, null, 0);
            first.IsSummon = true;
            first.CastCell = firstCell;
            var second = Candidate(129, 3, 990d, null, 0);
            second.IsSummon = true;
            second.CastCell = secondCell;

            var plan = new AdventurerTurnPlanner().BuildPlan(new[] { first, second }, 6, 3);

            Assert.Single(plan.Actions.Where(action => action.SpellId == 129));
        }

        [Fact]
        public void BuildPlan_Seed19UsesFossileBeforeBouftouCanChangeLineOfSight()
        {
            var bouftou = Candidate(35, 4, 200d, null, 0);
            bouftou.IsSummon = true;
            bouftou.CastCell = new Cell(9) { Id = 218 };
            var fossile = Candidate(28, 3, 100d, null, 0);
            fossile.IsDamage = true;
            fossile.EstimatedDamage = 100;
            fossile.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { bouftou, fossile },
                availableAp: 11,
                availableMp: 6);

            Assert.Equal(new[] { 28, 28, 35 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_SummonerRoleCastsBouftouBeforeFossile()
        {
            var bouftou = Candidate(35, 4, 200d, null, 0);
            bouftou.IsSummon = true;
            bouftou.CastCell = new Cell(9) { Id = 218 };
            var fossile = Candidate(28, 3, 100d, null, 0);
            fossile.IsDamage = true;
            fossile.EstimatedDamage = 100;
            fossile.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { bouftou, fossile },
                availableAp: 11,
                availableMp: 6,
                preferSummonBeforeDamage: true);

            Assert.Equal(35, plan.Actions[0].SpellId);
            Assert.Contains(28, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_RespectsCastsAlreadyDoneThisTurnForPerTurnLimit()
        {
            var candidate = Candidate(50, 2, 30d, null, 0);
            candidate.IsDamage = true;
            candidate.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { candidate },
                6,
                3,
                new Dictionary<int, int> { { 50, 1 } });

            Assert.Equal(new[] { 50 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(2, plan.PlannedApCost);
        }

        [Fact]
        public void BuildPlan_RespectsCastsAlreadyDoneThisTurnForPerTargetLimit()
        {
            // Null-target candidates are keyed "spellId:cell:castCellId" by the
            // planner, which is the same key the runtime history seed uses.
            var candidate = Candidate(50, 2, 30d, null, 0);
            candidate.IsDamage = true;
            candidate.Semantic = new SpellSemantic { MaxCastPerTarget = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { candidate },
                6,
                3,
                null,
                new Dictionary<string, int> { { "50:cell:0", 1 } });

            Assert.Equal(new[] { 50 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(2, plan.PlannedApCost);
        }

        [Fact]
        public void WholeTurnMechanicHookKeepsAProfitableCompleteXelorSequence()
        {
            var proposal = new AdventurerCandidate
            {
                SpellId = 13287,
                ApCost = 2,
                ReservedAp = 3,
                PlannedSetupSpellId = 13258,
                PlannedSetupApCost = 2,
                PlannedFollowUpSpellId = 13244,
                PlannedFollowUpApCost = 3,
                PlannedFollowUpConsumesTelefrag = true,
                PlannedApReward = 2,
                ExpectedPayoff = 45d,
                MechanicPayoffEvaluated = true
            };
            var direct = new AdventurerCandidate
            {
                SpellId = 13256,
                IsDamage = true,
                EstimatedDamage = 34,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                Priority = AdventurerCandidatePriority.StrongImmediate
            };
            var simplePlan = new AdventurerTurnPlan(
                null,
                new[] { direct },
                plannedApCost: 4,
                plannedMpCost: 0,
                score: 246d,
                estimatedDamage: 34d);

            var kept = new AdventurerPlanner().EvaluateWholeTurnMechanicProposals(
                AdventurerContext.CreateTest(PlayableBreedEnum.Xelor, AdventurerElement.Water),
                new[] { proposal },
                simplePlan);

            Assert.Contains(proposal, kept);
        }

        [Fact]
        public void WholeTurnPlanComparesTheXelorSequenceWithOneSimpleBaseline()
        {
            var direct = Candidate(13256, 4, 246d, null, 0);
            direct.IsDamage = true;
            direct.EstimatedDamage = 34;
            direct.TargetLifePoints = 500;
            direct.TargetMaxLifePoints = 500;
            var proposal = Candidate(13287, 2, 45d, null, 0, isSetup: true);
            proposal.IsSummon = true;
            proposal.ReservedAp = 3;
            proposal.PlannedSetupSpellId = 13258;
            proposal.PlannedSetupApCost = 2;
            proposal.PlannedFollowUpSpellId = 13244;
            proposal.PlannedFollowUpApCost = 3;
            proposal.PlannedFollowUpConsumesTelefrag = true;
            proposal.PlannedApReward = 2;
            proposal.ExpectedPayoff = 45d;
            proposal.MechanicPayoffEvaluated = true;
            proposal.Priority = AdventurerCandidatePriority.StrategicSetup;

            var plan = new AdventurerPlanner().BuildComparedTurnPlan(
                AdventurerContext.CreateTest(PlayableBreedEnum.Xelor, AdventurerElement.Water),
                new[] { direct },
                new[] { proposal },
                availableAp: 6,
                availableMp: 3);

            Assert.Equal(13287, plan.Actions.First().SpellId);
        }

        [Fact]
        public void WholeTurnPlanUsesTheVerifiedXelorSetupWithoutAppendingDirectDamage()
        {
            var direct = Candidate(13244, 3, 1000d, null, 0);
            direct.IsDamage = true;
            var proposal = Candidate(13252, 3, 100d, null, 0, isSetup: true);
            proposal.IsDamage = true;
            proposal.MechanicPayoffEvaluated = true;
            proposal.PlannedFollowUpSpellId = 13244;
            proposal.PlannedFollowUpApCost = 3;
            proposal.PlannedFollowUpConsumesTelefrag = true;

            var plan = new AdventurerPlanner().BuildComparedTurnPlan(
                AdventurerContext.CreateTest(PlayableBreedEnum.Xelor, AdventurerElement.Fire),
                new[] { direct },
                new[] { proposal },
                availableAp: 6,
                availableMp: 3);

            Assert.Equal(new[] { 13252 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_Seed41KeepsEarthFrappeTelefragReplanOverPlainDamage()
        {
            var frappe = Candidate(13252, 3, 1000d, null, 0, isSetup: true);
            frappe.IsDamage = true;
            frappe.EstimatedDamage = 150;
            frappe.Priority = AdventurerCandidatePriority.StrategicSetup;
            frappe.ReservedAp = 1;
            frappe.Semantic = new SpellSemantic { MaxCastPerTurn = 3 };
            frappe.Semantic.Movements.Add(new MovementEffectSemantic
            {
                Type = MovementType.SwitchPosition
            });

            var demotivation = Candidate(13248, 3, 700d, null, 0);
            demotivation.IsDamage = true;
            demotivation.EstimatedDamage = 600;
            demotivation.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { frappe, demotivation },
                availableAp: 10,
                availableMp: 1);

            Assert.Equal(new[] { 13252 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_Seed59KeepsAirFrappeTelefragReplanOverRepeatedGelure()
        {
            var frappe = Candidate(13252, 3, 1000d, null, 0, isSetup: true);
            frappe.IsDamage = true;
            frappe.EstimatedDamage = 50;
            frappe.Priority = AdventurerCandidatePriority.StrategicSetup;
            frappe.ReservedAp = 1;
            frappe.Semantic = new SpellSemantic { MaxCastPerTurn = 3 };
            frappe.Semantic.Movements.Add(new MovementEffectSemantic
            {
                Type = MovementType.SwitchPosition
            });

            var gelure = Candidate(13245, 2, 300d, null, 0);
            gelure.IsDamage = true;
            gelure.EstimatedDamage = 124;
            gelure.Semantic = new SpellSemantic { MaxCastPerTurn = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { frappe, gelure },
                availableAp: 9,
                availableMp: 3);

            Assert.Equal(new[] { 13252 }, plan.Actions.Select(action => action.SpellId));
        }

        [Fact]
        public void BuildPlan_ReservedApProtectsTheXelorChainWithoutChangingRuntimeCost()
        {
            var sequenceStart = Candidate(13287, 2, 500d, null, 0, isSetup: true);
            sequenceStart.IsSummon = true;
            sequenceStart.ReservedAp = 3;
            sequenceStart.MechanicPayoffEvaluated = true;
            sequenceStart.ExpectedPayoff = 45d;
            var simpleHit = Candidate(13256, 2, 100d, null, 0);
            simpleHit.IsDamage = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { sequenceStart, simpleHit },
                availableAp: 6,
                availableMp: 3);

            Assert.Equal(new[] { 13287 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(2, plan.PlannedApCost);
        }

        [Fact]
        public void BuildPlan_XelorConsumerIsAloneSoTheRealTelefragStateCanBeReplanned()
        {
            var advisorConsumer = Candidate(13244, 3, 1000d, null, 0);
            advisorConsumer.IsDamage = true;
            advisorConsumer.RequiresImmediateReplan = true;
            advisorConsumer.Semantic = new SpellSemantic { MaxCastPerTarget = 2 };
            var generatedConsumer = Candidate(13244, 3, 900d, null, 0);
            generatedConsumer.IsDamage = true;
            generatedConsumer.RequiresImmediateReplan = true;
            generatedConsumer.Semantic = new SpellSemantic { MaxCastPerTarget = 2 };

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { advisorConsumer, generatedConsumer },
                availableAp: 6,
                availableMp: 3);

            Assert.Single(plan.Actions);
            Assert.Equal(13244, plan.Actions[0].SpellId);
        }

        [Theory]
        [InlineData(SpellCapability.Teleports)]
        [InlineData(SpellCapability.Pushes)]
        [InlineData(SpellCapability.Pulls)]
        [InlineData(SpellCapability.Attracts)]
        [InlineData(SpellCapability.Repels)]
        [InlineData(SpellCapability.SwitchesPosition)]
        [InlineData(SpellCapability.Carries)]
        [InlineData(SpellCapability.Throws)]
        public void ChangesActorPosition_UsesRecursiveMovementCapabilities(SpellCapability capability)
        {
            var candidate = new AdventurerCandidate
            {
                Semantic = new SpellSemantic { Capabilities = capability }
            };

            Assert.True(AdventurerTurnPlanner.ChangesActorPosition(candidate));
        }

        [Fact]
        public void BuildPlan_OuginakReserveKeepsItsRuntimeCostUnchanged()
        {
            var preyMark = Candidate(8310, 1, 200d, null, 0, isSetup: true);
            preyMark.ReservedAp = 1;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { preyMark },
                availableAp: 2,
                availableMp: 3);

            Assert.Equal(new[] { 8310 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(1, plan.PlannedApCost);
        }

        [Fact]
        public void BuildPlan_SacrieurCandidatesWithoutReserveKeepTheirCombination()
        {
            var mutilation = Candidate(12737, 2, 150d, null, 0, isSetup: true);
            var dominantAttack = Candidate(12734, 3, 200d, null, 0);
            dominantAttack.IsDamage = true;

            var plan = new AdventurerTurnPlanner().BuildPlan(
                new[] { mutilation, dominantAttack },
                availableAp: 5,
                availableMp: 3);

            Assert.Equal(new[] { 12737, 12734 }, plan.Actions.Select(action => action.SpellId));
            Assert.Equal(5, plan.PlannedApCost);
        }

        private static AdventurerCandidate Candidate(
            int spellId,
            int apCost,
            double score,
            Cell moveCell,
            int movementCost,
            bool isSetup = false)
        {
            return new AdventurerCandidate
            {
                SpellId = spellId,
                ApCost = apCost,
                Score = score,
                Priority = AdventurerCandidatePriority.StrongImmediate,
                IsSetup = isSetup,
                MoveCell = moveCell,
                MovementCost = movementCost
            };
        }
    }
}

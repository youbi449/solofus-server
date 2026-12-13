using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerKitingRulesTests
    {
        [Fact]
        public void RangedThreat_DoesNotBlockAnAttackPosition()
        {
            Assert.False(AdventurerMovementPolicy.IsHardMeleeDanger(
                PlayableBreedEnum.Enutrof,
                enemiesAbleToReachMelee: 0,
                currentLife: 300,
                maximumLife: 400,
                shield: 0));
        }

        [Fact]
        public void SelfCenteredDamageSpell_IsRecognizedAsAnAttackOpening()
        {
            var semantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF | SpellTargetType.ENEMY_ALL,
                Range = 0,
                ZoneSize = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Air,
                Min = 10,
                Max = 10
            });

            Assert.True(AdventurerActions.IsSelfCenteredDamageSpell(semantic));
        }

        [Fact]
        public void SelfOnlyDamageBuff_IsNotAnOffensiveSelfCenteredAttack()
        {
            var semantic = new SpellSemantic
            {
                TargetTypes = SpellTargetType.SELF | SpellTargetType.ALLY_ALL,
                Range = 0,
                ZoneSize = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Neutral,
                Min = 10,
                Max = 10
            });

            Assert.False(AdventurerActions.IsDirectOffensiveSpell(2880, semantic));
            Assert.False(AdventurerActions.IsSelfCenteredDamageSpell(semantic));
        }

        [Fact]
        public void NonTank_RefusesAnEnemyAbleToReachMelee()
        {
            Assert.True(AdventurerMovementPolicy.IsHardMeleeDanger(
                PlayableBreedEnum.Enutrof,
                enemiesAbleToReachMelee: 1,
                currentLife: 300,
                maximumLife: 400,
                shield: 0));
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Sacrieur)]
        [InlineData(PlayableBreedEnum.Feca)]
        [InlineData(PlayableBreedEnum.Ouginak)]
        public void HealthyTank_AcceptsUpToTwoEnemiesAtMelee(PlayableBreedEnum breed)
        {
            Assert.False(AdventurerMovementPolicy.IsHardMeleeDanger(
                breed,
                enemiesAbleToReachMelee: 2,
                currentLife: 251,
                maximumLife: 500,
                shield: 0));
        }

        [Fact]
        public void Tank_RefusesThreeEnemiesAtMelee()
        {
            Assert.True(AdventurerMovementPolicy.IsHardMeleeDanger(
                PlayableBreedEnum.Feca,
                enemiesAbleToReachMelee: 3,
                currentLife: 500,
                maximumLife: 500,
                shield: 200));
        }

        [Fact]
        public void Reposition_PrefersMoreAttackOptionsEvenWhenCloser()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPositionProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 2,
                currentDistanceToTarget: 8,
                candidateDistanceToTarget: 5));
        }

        [Fact]
        public void Iop_AllowsShortRangeApproachBeforeAnAttackIsReachable()
        {
            Assert.True(AdventurerMovementPolicy.IsShortRangeApproachProgress(
                PlayableBreedEnum.Iop,
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentDistanceToTarget: 12,
                candidateDistanceToTarget: 9));
        }

        [Fact]
        public void RangedAdventurer_DoesNotUseTheIopShortRangeApproachRule()
        {
            Assert.False(AdventurerMovementPolicy.IsShortRangeApproachProgress(
                PlayableBreedEnum.Enutrof,
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentDistanceToTarget: 12,
                candidateDistanceToTarget: 9));
        }

        [Fact]
        public void Reposition_AllowsLateralMoveThatOpensLineOfSight()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPositionProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 1,
                currentDistanceToTarget: 6,
                candidateDistanceToTarget: 6));
        }

        [Fact]
        public void Reposition_RejectsMovingFartherWithoutOpeningAnAttack()
        {
            Assert.False(AdventurerMovementPolicy.IsAttackPositionProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentDistanceToTarget: 6,
                candidateDistanceToTarget: 8));
        }

        [Fact]
        public void ControlledProgress_AllowsTackleRiskWhenItOpensAnAttack()
        {
            Assert.True(AdventurerMovementPolicy.IsControlledProgressMove(
                currentAttackOptions: 0,
                candidateAttackOptions: 1,
                currentDistanceToTarget: 8,
                candidateDistanceToTarget: 8,
                hardMeleeDanger: false,
                allowsEnemyContact: false));
        }

        [Fact]
        public void ControlledProgress_AllowsTackleRiskWhenItReducesDistance()
        {
            Assert.True(AdventurerMovementPolicy.IsControlledProgressMove(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentDistanceToTarget: 12,
                candidateDistanceToTarget: 9,
                hardMeleeDanger: false,
                allowsEnemyContact: false));
        }

        [Fact]
        public void ControlledProgress_RejectsHardMeleeDanger()
        {
            Assert.False(AdventurerMovementPolicy.IsControlledProgressMove(
                currentAttackOptions: 0,
                candidateAttackOptions: 1,
                currentDistanceToTarget: 8,
                candidateDistanceToTarget: 8,
                hardMeleeDanger: true,
                allowsEnemyContact: false));
        }

        [Fact]
        public void ControlledReposition_AllowsShortThreatenedRetreatWithinBand()
        {
            Assert.True(AdventurerMovementPolicy.IsControlledReposition(
                currentCellThreatened: true,
                hardMeleeDanger: false,
                candidateWithinPreferredBand: true,
                currentDistanceToTarget: 2,
                candidateDistanceToTarget: 4,
                movementBudget: 3));
        }

        [Fact]
        public void ControlledReposition_RejectsRetreatBeyondMovementBudget()
        {
            Assert.False(AdventurerMovementPolicy.IsControlledReposition(
                currentCellThreatened: true,
                hardMeleeDanger: false,
                candidateWithinPreferredBand: true,
                currentDistanceToTarget: 2,
                candidateDistanceToTarget: 7,
                movementBudget: 3));
        }

        [Theory]
        [InlineData(true, false, true)]
        [InlineData(false, true, true)]
        [InlineData(false, false, false)]
        public void EndCellSelection_UsesMovementHistoryAsFinalRule(
            bool isCurrentCell,
            bool canVisit,
            bool expected)
        {
            Assert.Equal(expected, AdventurerMovementPolicy.IsEndCellSelectable(isCurrentCell, canVisit));
        }

        [Fact]
        public void Reposition_AllowsDetourThatShortensThePathToLineOfSight()
        {
            Assert.True(AdventurerMovementPolicy.IsLineOfSightRouteProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentPathToAttackOpening: 8,
                candidatePathToAttackOpening: 6,
                currentDistanceToTarget: 6,
                candidateDistanceToTarget: 10));
        }

        [Fact]
        public void Reposition_RejectsDetourThatDoesNotShortenTheLineOfSightRoute()
        {
            Assert.False(AdventurerMovementPolicy.IsLineOfSightRouteProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentPathToAttackOpening: 6,
                candidatePathToAttackOpening: 6,
                currentDistanceToTarget: 6,
                candidateDistanceToTarget: 10));
        }

        [Fact]
        public void Reposition_RejectsLongerDetourWithoutAnAttackOpening()
        {
            Assert.False(AdventurerMovementPolicy.IsLineOfSightRouteProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentPathToAttackOpening: 6,
                candidatePathToAttackOpening: 8,
                currentDistanceToTarget: 6,
                candidateDistanceToTarget: 10));
        }

        [Fact]
        public void Reposition_RejectsCloserCellWhenBothRoutesHaveNoAttackOpening()
        {
            Assert.False(AdventurerMovementPolicy.IsLineOfSightRouteProgress(
                currentAttackOptions: 0,
                candidateAttackOptions: 0,
                currentPathToAttackOpening: int.MaxValue,
                candidatePathToAttackOpening: int.MaxValue,
                currentDistanceToTarget: 20,
                candidateDistanceToTarget: 12));
        }

        [Fact]
        public void EndTurn_HoldsWhenThreatenedAndNoAttackPlanExists()
        {
            Assert.True(AdventurerMovementPolicy.ShouldAvoidSafeScoreFallback(
                currentCellThreatened: true,
                currentFutureAttackOptions: 0));
        }

        [Fact]
        public void EndTurn_AllowsSafeScoreFallbackWhenAnAttackPlanExists()
        {
            Assert.False(AdventurerMovementPolicy.ShouldAvoidSafeScoreFallback(
                currentCellThreatened: true,
                currentFutureAttackOptions: 1));
        }

        [Theory]
        [InlineData(true, 1, 3, true)]
        [InlineData(true, 0, 3, false)]
        [InlineData(false, 1, 3, false)]
        [InlineData(true, 1, 0, false)]
        public void EndTurn_FleesAfterActionWhenTheCurrentCellRemainsThreatened(
            bool actionSucceeded,
            int enemiesThatCanReachAndAttack,
            int remainingMp,
            bool expected)
        {
            Assert.Equal(expected, AdventurerMovementPolicy.ShouldFleeAfterAction(
                actionSucceeded,
                enemiesThatCanReachAndAttack,
                remainingMp));
        }

        [Fact]
        public void Pathfinding_RejectsBombWallCellForEveryFighter()
        {
            Assert.True(AIFightCellsInformationProvider.IsBombWallCell(
                new short[] { 119, 122 },
                119));
            Assert.False(AIFightCellsInformationProvider.IsBombWallCell(
                new short[] { 119, 122 },
                123));
        }

        [Fact]
        public void RangedThreat_AllowsRouteProgressWhenRetreatPmRemain()
        {
            Assert.True(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: false,
                allowsEnemyContact: false,
                hasRetreatMovement: true));
        }

        [Fact]
        public void HardMeleeDanger_StillRejectsRouteProgress()
        {
            Assert.False(AdventurerMovementPolicy.IsAttackPreparationAllowed(
                improvesAttackPlan: true,
                cellIsSafe: false,
                hardMeleeDanger: true,
                allowsEnemyContact: false,
                hasRetreatMovement: true));
        }

        [Fact]
        public void MovementHistory_RejectsReturningToAVisitedCellWithoutProgress()
        {
            var history = new AdventurerMovementHistory();

            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: 10);
            history.RecordMove(171, 199);

            Assert.False(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_KeepsVisitedCellsAfterAnActionSpentAp()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(171, 199);

            history.BeginTurn(previousTurnSpentAp: true, tacticalTargetId: 10);

            Assert.False(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_ClearsImmediatelyAfterProgress()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(171, 199);

            history.MarkProgress();

            Assert.True(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_RejectsImmediateReverseAfterProgress()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(203, 175);
            history.MarkProgress();

            Assert.True(history.WouldReverse(175, 203));
            Assert.False(history.WouldReverse(175, 140));
        }

        [Fact]
        public void MovementHistory_AllowsImmediateReverseWhenItIsBoundToAProvenAction()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(100, 101);

            Assert.True(history.CanVisitForBoundAction(100, hasBoundAction: true));
            Assert.False(history.WouldReverseForBoundAction(101, 100, hasBoundAction: true));
        }

        [Fact]
        public void MovementHistory_AllowsImmediateReverseWhenItStillProgressesTowardAnAttack()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(100, 101);

            Assert.True(history.CanVisitForProgress(
                100,
                "Pandawa movement policy attack_preparation",
                hasBoundAction: false));
            Assert.True(history.CanFollowImmediateMove(
                101,
                100,
                "Pandawa movement policy attack_preparation",
                hasBoundAction: false));
            Assert.False(history.CanFollowImmediateMove(
                101,
                100,
                "setup_position",
                hasBoundAction: false));
        }

        [Fact]
        public void MovementHistory_RejectsReverseInsideAPlannedPath()
        {
            var history = new AdventurerMovementHistory();
            history.RecordPath(new short[] { 203, 189, 175 });
            history.MarkProgress();

            Assert.True(history.WouldReversePath(new short[] { 175, 189, 203 }));
            Assert.False(history.WouldReversePath(new short[] { 175, 160, 146 }));
        }

        [Fact]
        public void MovementHistory_AllowsReversedPathWhenItStillProgressesTowardAnAttack()
        {
            var history = new AdventurerMovementHistory();
            history.RecordPath(new short[] { 203, 189, 175 });
            history.MarkProgress();

            Assert.True(history.CanFollowPath(
                new short[] { 175, 189, 203 },
                "Pandawa movement policy attack_preparation"));
            Assert.False(history.CanFollowPath(
                new short[] { 175, 189, 203 },
                "setup_position"));
        }

        [Fact]
        public void MovementHistory_ClearsWhenTacticalTargetChanges()
        {
            var history = new AdventurerMovementHistory();
            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: 10);
            history.RecordMove(171, 199);

            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: 20);

            Assert.True(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_KeepsVisitedCellsWhenTargetCellChanges()
        {
            var history = new AdventurerMovementHistory();
            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: 10, tacticalTargetCellId: 200);
            history.RecordMove(171, 199);

            history.BeginTurn(previousTurnSpentAp: false, tacticalTargetId: 10, tacticalTargetCellId: 201);

            Assert.False(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_ClearsAfterOneTurnWithoutProgress()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(171, 199);

            history.RecordNoProgress();
            Assert.True(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_ClearsOnlyWhenApMpAndCellAreUnchanged()
        {
            var history = new AdventurerMovementHistory();
            history.RecordMove(171, 199);

            history.RecordIdleTurn(
                actionPointsUnchanged: true,
                movementPointsUnchanged: false,
                cellUnchanged: true);
            Assert.False(history.CanVisit(171));

            history.RecordIdleTurn(
                actionPointsUnchanged: true,
                movementPointsUnchanged: true,
                cellUnchanged: true);
            Assert.True(history.CanVisit(171));
        }

        [Fact]
        public void MovementHistory_TrimsOldestVisitedCellsBeyondTheTrackedMoveLimit()
        {
            var history = new AdventurerMovementHistory();

            for (var i = 0; i < 11; i++)
                history.RecordMove((short)(300 + i * 2), (short)(301 + i * 2));

            Assert.True(history.CanVisit(300));
            Assert.True(history.CanVisit(301));
            Assert.False(history.CanVisit(320));
            Assert.False(history.CanVisit(321));
        }
    }
}

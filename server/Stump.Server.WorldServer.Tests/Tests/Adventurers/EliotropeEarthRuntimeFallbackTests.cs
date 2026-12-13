using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class EliotropeEarthRuntimeFallbackTests
    {
        [Fact]
        public void PortalBudgetTimeoutForcesFallbackBeforeTheGlobalDeadline()
        {
            Assert.True(BreedRotationBook.ShouldUsePlannerDeadlineFallback(
                forceFallback: true,
                hasPlannerDeadline: true,
                plannerBudgetExpired: false,
                fallbackAlreadyUsed: false));

            Assert.False(BreedRotationBook.ShouldUsePlannerDeadlineFallback(
                forceFallback: false,
                hasPlannerDeadline: true,
                plannerBudgetExpired: false,
                fallbackAlreadyUsed: false));
        }

        [Fact]
        public void PortalOnlyRejectedDamageCannotBlockARebuildMove()
        {
            Assert.False(AdventurerActions.ShouldTreatCurrentCellDamageAsAvailable(
                zoneHitsTarget: true,
                contractHasMeaningfulOutcome: true,
                executionAllowsDamage: false));

            Assert.True(AdventurerActions.ShouldTreatCurrentCellDamageAsAvailable(
                zoneHitsTarget: true,
                contractHasMeaningfulOutcome: true,
                executionAllowsDamage: true));
        }

        [Fact]
        public void PortalMovementContinuesWhileActionPointsRemain()
        {
            Assert.True(BreedRotationBook.ShouldStopAfterEliotropePortalMove(
                planHasActions: false,
                moved: true,
                hasCurrentCellDirectDamage: false,
                remainingAp: 0));

            Assert.False(BreedRotationBook.ShouldStopAfterEliotropePortalMove(
                planHasActions: false,
                moved: true,
                hasCurrentCellDirectDamage: false,
                remainingAp: 10));
        }

        [Fact]
        public void PortalMovementDoesNotSpendDirectDamageBeforeLeavingItsCastCell()
        {
            Assert.False(BreedRotationBook.ShouldProtectDirectDamageBeforeEliotropeMovement(
                isEliotrope: true,
                planHasExecutableActions: false,
                hasMovement: true,
                hasCurrentCellDirectDamage: true,
                usablePortalCount: 4,
                remainingAp: 11));

            Assert.False(BreedRotationBook.ShouldProtectDirectDamageBeforeEliotropeMovement(
                isEliotrope: true,
                planHasExecutableActions: false,
                hasMovement: true,
                hasCurrentCellDirectDamage: false,
                usablePortalCount: 4,
                remainingAp: 11));

            Assert.False(BreedRotationBook.ShouldProtectDirectDamageBeforeEliotropeMovement(
                isEliotrope: true,
                planHasExecutableActions: true,
                hasMovement: true,
                hasCurrentCellDirectDamage: true,
                usablePortalCount: 4,
                remainingAp: 11));

            Assert.False(BreedRotationBook.ShouldProtectDirectDamageBeforeEliotropeMovement(
                isEliotrope: true,
                planHasExecutableActions: false,
                hasMovement: true,
                hasCurrentCellDirectDamage: true,
                usablePortalCount: 1,
                remainingAp: 11));
        }

        [Fact]
        public void PortalMovementDoesNotSpendDirectDamageOnTheFinalCell()
        {
            Assert.False(BreedRotationBook.ShouldSpendDirectDamageAfterEliotropeMovement(
                movementOnly: true,
                hasCurrentCellDirectDamage: true,
                remainingAp: 11));

            Assert.False(BreedRotationBook.ShouldSpendDirectDamageAfterEliotropeMovement(
                movementOnly: true,
                hasCurrentCellDirectDamage: false,
                remainingAp: 11));

            Assert.False(BreedRotationBook.ShouldSpendDirectDamageAfterEliotropeMovement(
                movementOnly: true,
                hasCurrentCellDirectDamage: true,
                remainingAp: 0));
        }

        [Theory]
        [InlineData(0, false, false, true)]
        [InlineData(1, true, false, true)]
        [InlineData(1, false, false, false)]
        [InlineData(1, true, true, false)]
        public void EliotropeController_ReentersAfterEachPortalActionUntilNeutral(
            int replans,
            bool isEliotrope,
            bool neutralAlreadyCast,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldCollectMechanicIntent(
                    replans,
                    isEliotrope,
                    neutralAlreadyCast));
        }

        [Theory]
        [InlineData(false, 3, 3)]
        [InlineData(true, 3, 5)]
        [InlineData(true, 8, 8)]
        public void EliotropeBudget_AllowsRetreatTwoPortalsDamageAndNeutral(
            bool isEliotrope,
            int configuredBudget,
            int expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.GetBreedReplanBudget(
                    isEliotrope,
                    configuredBudget));
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        public void EliotropeBoundedSetup_ContinuesUntilTwoPortalCasts(
            int portalSetupCount,
            bool expected)
        {
            Assert.Equal(
                expected,
                BreedRotationBook.ShouldStopAfterBoundedEliotropeSetup(
                    isEliotrope: true,
                    proposalsOnly: true,
                    plannerBudgetExpired: true,
                    executedActionCount: 1,
                    planContainsDamage: false,
                    portalSetupCount: portalSetupCount));
        }

        [Fact]
        public void EliotropePlannerBudget_AllowsTheTwoPortalSequence()
        {
            Assert.Equal(
                1200,
                BreedRotationBook.GetPlannerBudgetMilliseconds(
                    isEliotrope: true,
                    configuredBudget: 2000));
        }

        [Fact]
        public void PlannerBudget_RaisesStaleSubFiveSecondConfigsToFiveSeconds()
        {
            Assert.Equal(
                5000,
                BreedRotationBook.GetPlannerBudgetMilliseconds(
                    isEliotrope: false,
                    configuredBudget: 150));
        }
    }
}

using System;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Two-turn macro-plan coordinator: pure state-machine contract — intent
    /// remember/expire, follow-up bonus decay and plan completion.
    /// </summary>
    public sealed class TwoTurnPlanCoordinatorTests
    {
        [Fact]
        public void RememberedSetupIsReturnedAsActiveIntentOnSameRound()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(3, 153, 42d, 120d, 200d, "test");

            var intent = coordinator.GetActiveIntent(3);

            Assert.NotNull(intent);
            Assert.Equal(153, intent.SetupSpellId);
            Assert.Equal(42d, intent.TargetId);
        }

        [Fact]
        public void IntentExpiresAfterTwoRounds()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");

            Assert.NotNull(coordinator.GetActiveIntent(2));
            Assert.Null(coordinator.GetActiveIntent(4));
        }

        [Fact]
        public void FollowUpBonusIsFullForDamageOnPlannedTarget()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");

            var bonus = coordinator.EvaluateFollowUpBonus(2, 141, 42d, isDamage: true);

            // decay 0.8 * min(45, 120*0.35=42) = 33.6
            Assert.Equal(33.6d, bonus, 1);
        }

        [Fact]
        public void FollowUpBonusIsHalfForDamageOnAnotherTarget()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");

            var planned = coordinator.EvaluateFollowUpBonus(2, 141, 42d, isDamage: true);
            var other = coordinator.EvaluateFollowUpBonus(2, 141, 99d, isDamage: true);

            Assert.Equal(planned * 0.5d, other, 1);
        }

        [Fact]
        public void SetupSpellDoesNotFarmItsOwnBonus()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");

            var bonus = coordinator.EvaluateFollowUpBonus(1, 153, 42d, isDamage: true);

            Assert.Equal(0d, bonus);
        }

        [Fact]
        public void CompletingThePlanStopsTheBonuses()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");
            coordinator.CompletePlan(141, 42d);

            var bonus = coordinator.EvaluateFollowUpBonus(1, 141, 42d, isDamage: true);

            Assert.Equal(0d, bonus);
        }

        [Fact]
        public void NotifyRoundExpiresStaleIntents()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "test");
            coordinator.NotifyRound(5);

            Assert.Null(coordinator.GetActiveIntent(5));
        }

        [Fact]
        public void RememberingRequiresARealPayoff()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 0d, 200d, "no payoff");

            Assert.Null(coordinator.GetActiveIntent(1));
        }

        [Fact]
        public void CustomLifetimeExtendsTheWindowToThreeRounds()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 14574, 42d, 120d, 200d, "portal network", maxAgeRounds: 3);

            Assert.NotNull(coordinator.GetActiveIntent(1));
            Assert.NotNull(coordinator.GetActiveIntent(3));
            Assert.NotNull(coordinator.GetActiveIntent(4));
            Assert.Null(coordinator.GetActiveIntent(5));
        }

        [Fact]
        public void DefaultLifetimeStaysAtTwoRounds()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 153, 42d, 120d, 200d, "default");

            Assert.NotNull(coordinator.GetActiveIntent(3));
            Assert.Null(coordinator.GetActiveIntent(4));
        }

        [Fact]
        public void CustomLifetimeAtLeastOneRound()
        {
            var coordinator = new TwoTurnPlanCoordinator();
            coordinator.RememberSetup(1, 14574, 42d, 120d, 200d, "portal", maxAgeRounds: 0);

            Assert.NotNull(coordinator.GetActiveIntent(1));
            Assert.Null(coordinator.GetActiveIntent(3));
        }
    }
}

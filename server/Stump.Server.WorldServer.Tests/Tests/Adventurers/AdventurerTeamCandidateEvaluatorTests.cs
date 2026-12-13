using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTeamCandidateEvaluatorTests
    {
        [Fact]
        public void DamageCandidateReceivesTheSharedFocusScore()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Cra,
                AdventurerElement.Fire);
            PublishToNextSnapshot(context, new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 300d,
                reason: "team can finish target"));
            var candidate = new AdventurerCandidate
            {
                SpellId = 161,
                IsDamage = true,
                TargetId = 42,
                EstimatedDamage = 180
            };

            var evaluation = new AdventurerTeamCandidateEvaluator().Evaluate(
                context,
                actorId: 11,
                candidate);

            Assert.True(evaluation.Score > 0d);
            Assert.Equal(evaluation.Score, candidate.TeamSynergyScore);
            Assert.Equal("supports shared focus target", candidate.TeamSynergyReason);
        }

        [Fact]
        public void CandidateEvaluationUsesTheStableTeamSnapshot()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Cra,
                AdventurerElement.Fire);
            context.RefreshTeamSnapshot();
            var turnSnapshot = context.TeamSnapshot;
            context.TeamCoordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 11,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 300d,
                reason: "published after turn snapshot"));
            var candidate = new AdventurerCandidate
            {
                IsDamage = true,
                TargetId = 42,
                EstimatedDamage = 180
            };

            var evaluation = new AdventurerTeamCandidateEvaluator().Evaluate(
                context,
                actorId: 11,
                candidate);

            Assert.Empty(turnSnapshot.Intents);
            Assert.Equal(0d, evaluation.Score);
            Assert.Equal("no team adjustment", evaluation.Reason);
        }

        [Fact]
        public void PlannerRanksTheSharedFocusTargetAheadOfAnEquivalentAttack()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Cra,
                AdventurerElement.Fire);
            PublishToNextSnapshot(context, new AdventurerTeamIntent(
                AdventurerTeamIntentKind.FocusDamage,
                producerId: 10,
                consumerId: 0,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 300d,
                reason: "team can finish target"));
            var focused = DamageCandidate(200, 42);
            var other = DamageCandidate(100, 99);

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.RangedDamage,
                new[] { other, focused });

            Assert.Equal(focused, ranked[0]);
            Assert.True(focused.TeamSynergyScore > 0d);
        }

        [Fact]
        public void SuccessfulHealPublishesASupportReservationForTheNextAlly()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Fire);
            var heal = new AdventurerCandidate
            {
                SpellId = 126,
                TargetId = 42,
                TargetLifePoints = 100,
                TargetMaxLifePoints = 500,
                EstimatedHeal = 180,
                IsHeal = true,
                Semantic = new SpellSemantic { SpellId = 126 }
            };

            new AdventurerTeamOutcomePublisher().PublishSuccessfulCandidate(
                context,
                actorId: 10,
                heal);

            var intent = Assert.Single(context.TeamCoordinator.Snapshot.Intents);
            Assert.Equal(AdventurerTeamIntentKind.SupportReservation, intent.Kind);
            Assert.Equal("heal", intent.PurposeKey);
            Assert.Equal(42d, intent.TargetId);
        }

        [Fact]
        public void DirectTryCastHealPublishesOneObservedOutcome()
        {
            const int testSpellId = 70001;
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Fire);
            context.RefreshTeamSnapshot();
            var semantic = new SpellSemantic { SpellId = testSpellId, ApCost = 3 };
            semantic.Heals.Add(new HealEffectSemantic { Min = 80, Max = 80 });
            var actions = new AdventurerActions(
                context,
                knownSpells: new[] { testSpellId },
                castableSpells: new[] { testSpellId },
                spellFacts: new[] { new AdventurerSpellFacts(testSpellId, null, semantic) });

            var succeeded = actions.TryCastHeal(testSpellId, target: null, reason: "direct heal");

            Assert.True(succeeded);
            var observation = Assert.Single(context.TeamSnapshot.Observations);
            Assert.Equal(AdventurerTeamObservationKind.CastSucceeded, observation.Kind);
            Assert.Equal(testSpellId, observation.SpellId);
            var intent = Assert.Single(context.TeamSnapshot.Intents);
            Assert.Equal(AdventurerTeamIntentKind.SupportReservation, intent.Kind);
            Assert.Equal("heal", intent.PurposeKey);
        }

        [Fact]
        public void DirectTryCastReportsStructuredPolicyAndRuntimeRejections()
        {
            const int knownSpellId = 70002;
            const int unknownSpellId = 79999;
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Iop,
                AdventurerElement.Earth);
            context.RefreshTeamSnapshot();
            context.TeamCoordinator.Publish(new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 10,
                consumerId: 0,
                targetId: 0,
                targetCellId: 0,
                expectedValue: 100d,
                reason: "matching direct action",
                purposeKey: "test"));
            context.RefreshTeamSnapshot();
            var actions = new AdventurerActions(
                context,
                knownSpells: new[] { knownSpellId },
                castableSpells: new int[0]);

            Assert.False(actions.TryCast(unknownSpellId, target: null, reason: "unknown"));
            Assert.Equal(
                AdventurerTeamObservationKind.PolicyRejected,
                Assert.Single(context.TeamSnapshot.Observations).Kind);
            Assert.Single(context.TeamSnapshot.Intents);

            Assert.False(actions.TryCast(knownSpellId, target: null, reason: "runtime refused"));

            Assert.Equal(2, context.TeamSnapshot.Observations.Count);
            Assert.Equal(
                AdventurerTeamObservationKind.RuntimeRejected,
                context.TeamSnapshot.Observations.Last().Kind);
            Assert.Empty(context.TeamSnapshot.Intents);
        }

        [Fact]
        public void ExecuteReportsOneStructuredRuntimeRejection()
        {
            const int testSpellId = 70003;
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Iop,
                AdventurerElement.Earth);
            context.RefreshTeamSnapshot();
            var semantic = new SpellSemantic { SpellId = testSpellId, ApCost = 3 };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Earth,
                Min = 40,
                Max = 40
            });
            var actions = new AdventurerActions(
                context,
                knownSpells: new[] { testSpellId },
                castableSpells: new int[0],
                spellFacts: new[] { new AdventurerSpellFacts(testSpellId, null, semantic) });

            var succeeded = actions.Execute(new AdventurerCandidate
            {
                SpellId = testSpellId,
                Semantic = semantic,
                IsDamage = true,
                AllowOffDominantElement = true,
                Reason = "planner runtime refusal"
            });

            Assert.False(succeeded);
            var observation = Assert.Single(context.TeamSnapshot.Observations);
            Assert.Equal(AdventurerTeamObservationKind.RuntimeRejected, observation.Kind);
            Assert.Equal(testSpellId, observation.SpellId);
        }

        [Fact]
        public void ExecuteSuccessfulCastIsObservedOnlyOnce()
        {
            const int testSpellId = 70004;
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Iop,
                AdventurerElement.Earth);
            context.RefreshTeamSnapshot();
            var semantic = new SpellSemantic { SpellId = testSpellId, ApCost = 3 };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Earth,
                Min = 40,
                Max = 40
            });
            var actions = new AdventurerActions(
                context,
                knownSpells: new[] { testSpellId },
                castableSpells: new[] { testSpellId },
                spellFacts: new[] { new AdventurerSpellFacts(testSpellId, null, semantic) });

            var succeeded = actions.Execute(new AdventurerCandidate
            {
                SpellId = testSpellId,
                Semantic = semantic,
                IsDamage = true,
                AllowOffDominantElement = true,
                Reason = "single observed execute"
            });

            Assert.True(succeeded);
            Assert.Single(context.TeamSnapshot.Observations);
        }

        [Fact]
        public void EquivalentNonEmergencyHealReceivesTheTeamReservationPenalty()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Fire);
            PublishToNextSnapshot(context, new AdventurerTeamIntent(
                AdventurerTeamIntentKind.SupportReservation,
                producerId: 10,
                consumerId: 0,
                targetId: 42,
                targetCellId: 123,
                expectedValue: 180d,
                reason: "heal already reserved",
                purposeKey: "heal"));
            var secondHeal = new AdventurerCandidate
            {
                SpellId = 126,
                TargetId = 42,
                TargetLifePoints = 350,
                TargetMaxLifePoints = 500,
                EstimatedHeal = 120,
                IsHeal = true,
                Semantic = new SpellSemantic { SpellId = 126 }
            };

            var evaluation = new AdventurerTeamCandidateEvaluator().Evaluate(
                context,
                actorId: 11,
                secondHeal);

            Assert.True(evaluation.Score < 0d);
            Assert.Equal("equivalent support already reserved", evaluation.Reason);
        }

        private static AdventurerCandidate DamageCandidate(int spellId, int targetId)
        {
            var semantic = new SpellSemantic
            {
                SpellId = spellId,
                ApCost = 3,
                MaxCastPerTurn = 2
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 80,
                Max = 80
            });
            return new AdventurerCandidate
            {
                SpellId = spellId,
                Semantic = semantic,
                TargetId = targetId,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                EstimatedDamage = 80,
                IsDamage = true,
                ApCost = 3
            };
        }

        private static void PublishToNextSnapshot(
            AdventurerContext context,
            AdventurerTeamIntent intent)
        {
            context.RefreshTeamSnapshot();
            context.TeamCoordinator.Publish(intent);
            context.RefreshTeamSnapshot();
        }
    }
}

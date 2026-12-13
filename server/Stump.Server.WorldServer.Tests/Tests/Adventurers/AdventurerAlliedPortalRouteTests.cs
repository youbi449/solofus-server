using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerAlliedPortalRouteTests
    {
        [Fact]
        public void Route_RemainsValidWhenPortalOrderChanges()
        {
            var route = new AdventurerAlliedPortalRoute(
                AdventurerAlliedPortalRoute.BuildNetworkSignature(new[]
                {
                    new AdventurerPortalSnapshot(2, 210),
                    new AdventurerPortalSnapshot(1, 120)
                }),
                entryCellId: 120,
                exitCellId: 210,
                projectedTargetCellId: 330);

            var current = AdventurerAlliedPortalRoute.BuildNetworkSignature(new[]
            {
                new AdventurerPortalSnapshot(1, 120),
                new AdventurerPortalSnapshot(2, 210)
            });

            Assert.True(route.MatchesNetwork(current));
        }

        [Fact]
        public void Route_BecomesStaleWhenAPortalMoves()
        {
            var route = new AdventurerAlliedPortalRoute(
                AdventurerAlliedPortalRoute.BuildNetworkSignature(new[]
                {
                    new AdventurerPortalSnapshot(1, 120),
                    new AdventurerPortalSnapshot(2, 210)
                }),
                entryCellId: 120,
                exitCellId: 210,
                projectedTargetCellId: 330);

            var changed = AdventurerAlliedPortalRoute.BuildNetworkSignature(new[]
            {
                new AdventurerPortalSnapshot(1, 120),
                new AdventurerPortalSnapshot(2, 211)
            });

            Assert.False(route.MatchesNetwork(changed));
        }

        [Fact]
        public void Route_BecomesStaleWhenTargetMovesDiesOrChanges()
        {
            var route = new AdventurerAlliedPortalRoute(
                "1:120|2:210",
                entryCellId: 120,
                exitCellId: 210,
                projectedTargetCellId: 330,
                targetActorId: 42,
                targetCellId: 330,
                targetWasAlive: true);

            Assert.True(route.MatchesTarget(42, 330, true));
            Assert.False(route.MatchesTarget(42, 331, true));
            Assert.False(route.MatchesTarget(42, 330, false));
            Assert.False(route.MatchesTarget(99, 330, true));
        }

        [Fact]
        public void PortalCandidateGenerationStopsImmediatelyWhenPlanningExpired()
        {
            var deadlineChecks = 0;

            var candidates = new AdventurerAlliedPortalCandidateSource()
                .Generate(
                    context: null,
                    actions: null,
                    planningExpired: () =>
                    {
                        deadlineChecks++;
                        return true;
                    })
                .ToArray();

            Assert.Empty(candidates);
            Assert.Equal(1, deadlineChecks);
        }

        [Fact]
        public void PortalCandidateUsesTheSameBreedPolicyAsDirectCandidates()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Osamodas,
                AdventurerElement.Fire);
            var semantic = new SpellSemantic
            {
                SpellId = 12549,
                ApCost = 3,
                MaxCastPerTurn = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Air,
                Min = 20,
                Max = 23
            });
            var candidate = new AdventurerCandidate
            {
                SpellId = 12549,
                Semantic = semantic,
                IsDamage = true,
                IsPortalRouted = true,
                TargetId = 42,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500,
                EstimatedDamage = 22,
                ApCost = 3
            };

            var ranked = new AdventurerPlanner().RankCandidates(
                context,
                AdventurerCombatRole.DamageDealer,
                new[] { candidate });

            Assert.Empty(ranked);
            Assert.Equal("osamodas off-element damage rejected", candidate.RejectionReason);
        }

        [Fact]
        public void RoutedAttackCastsOnTheEntryAndKeepsTheRealImpactCell()
        {
            var route = new AdventurerAlliedPortalRoute("1:120|2:210", 120, 210, 330);
            var semantic = new SpellSemantic { SpellId = 161, ApCost = 3 };
            var entry = new Cell(0) { Id = 120 };

            var candidate = AdventurerAlliedPortalCandidateSource.CreateRoutedCandidate(
                new AdventurerSpellFacts(161, null, semantic),
                target: null,
                entryCell: entry,
                moveCell: null,
                movementCost: 0,
                estimatedDamage: 90,
                route: route);

            Assert.True(candidate.IsPortalRouted);
            Assert.Same(entry, candidate.CastCell);
            Assert.Equal((short)330, candidate.PortalRoute.ProjectedTargetCellId);
            Assert.Equal("ally portal attack", candidate.IntentPurpose);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Portal-only lock release (spec #159, ticket 4): the network viability
    /// predicate decides when the Eliotrope may spend its AP on a direct hit.
    /// </summary>
    public sealed class EliotropeNetworkViabilityTests
    {
        [Theory]
        [InlineData(1, 0, 0)]   // a routed shot exists: lock holds
        [InlineData(0, 1, 0)]   // a placement could open one: lock holds
        public void LockHoldsWhileTheNetworkRemainsViable(
            int routedShotOptions,
            int placementOptionsOpeningARoutedShot,
            int movementOptionsOpeningADirectShot)
        {
            Assert.False(EliotropePortalRules.IsNetworkNonViableForDirectFallback(
                routedShotOptions, placementOptionsOpeningARoutedShot, movementOptionsOpeningADirectShot, availableAp: 6));
        }

        [Fact]
        public void MovementOnlyDirectShotDoesNotKeepPortalLock()
        {
            Assert.True(EliotropePortalRules.IsNetworkNonViableForDirectFallback(
                routedShotOptions: 0,
                placementOptionsOpeningARoutedShot: 0,
                movementOptionsOpeningADirectShot: 1,
                availableAp: 6));
        }

        [Fact]
        public void LockReleasesWhenNothingCanOpenAShot()
        {
            Assert.True(EliotropePortalRules.IsNetworkNonViableForDirectFallback(
                routedShotOptions: 0, placementOptionsOpeningARoutedShot: 0, movementOptionsOpeningADirectShot: 0, availableAp: 6));
        }

        [Theory]
        [InlineData(true, false, 1)]
        [InlineData(true, true, 0)]
        [InlineData(false, false, 0)]
        public void ExhaustedCurrentNetworkIsNotCountedAsAPlacementOption(
            bool hasRemainingSetup,
            bool currentNetworkPlacementExhausted,
            int expected)
        {
            Assert.Equal(expected, EliotropePortalRules.CountPlacementOptionsForDirectFallback(
                hasRemainingSetup,
                currentNetworkPlacementExhausted));
        }

        [Fact]
        public void ZeroApKeepsThePreviousBehaviour()
        {
            // Without AP the lock question is moot: report viable so the
            // caller keeps its historic no-op behaviour (the lock never
            // creates a turn blanc by itself).
            Assert.False(EliotropePortalRules.IsNetworkNonViableForDirectFallback(
                routedShotOptions: 0, placementOptionsOpeningARoutedShot: 0, movementOptionsOpeningADirectShot: 0, availableAp: 0));
        }

        [Fact]
        public void ConjurationExposesEnemiesAndRejectsDirectUtilityCast()
        {
            var caster = CreateActor(10, 4, 4);
            var enemy = CreateActor(20, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eliotrope,
                AdventurerElement.Earth);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });

            var policy = new EliotropeAdventurerPolicy();
            var targets = policy.SelectActorTargets(
                context,
                EliotropeAdventurerPolicy.Conjuration,
                new SpellSemantic()).ToArray();

            Assert.Same(enemy, Assert.Single(targets));

            var rejected = policy.TryRejectCandidate(
                context,
                new AdventurerCandidate
                {
                    SpellId = EliotropeAdventurerPolicy.Conjuration,
                    Target = enemy,
                    CastCell = enemy.Cell,
                    IsPortalRouted = false
                },
                out var reason);

            Assert.True(rejected);
            Assert.Equal("conjuration requires portal-routed cast", reason);
        }

        [Fact]
        public void ConjurationAllowsPortalRoutedEnemyCandidate()
        {
            var caster = CreateActor(10, 4, 4);
            var enemy = CreateActor(20, 6, 4);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eliotrope,
                AdventurerElement.Earth);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Enemies", new List<FightActor> { enemy });

            var rejected = new EliotropeAdventurerPolicy().TryRejectCandidate(
                context,
                new AdventurerCandidate
                {
                    SpellId = EliotropeAdventurerPolicy.Conjuration,
                    Target = enemy,
                    CastCell = enemy.Cell,
                    IsPortalRouted = true
                },
                out var reason);

            Assert.False(rejected);
            Assert.Null(reason);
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
            typeof(CompanionActor)
                .GetProperty("Position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(
                    actor,
                    new ObjectPosition(null, new Cell(9) { Id = new MapPoint(x, y).CellId }),
                    null);
            return actor;
        }

        private static void SetContextProperty(AdventurerContext context, string property, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }
    }
}

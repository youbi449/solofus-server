using System;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class EniripsaHealingPriorityTests
    {
        [Fact]
        public void MotTapageur_OnEnemy_PrioritizesTheAllyHealInItsArea()
        {
            Assert.Equal(0d, EniripsaTacticalRules.GetEnemyCenteredHealBonus(25856, 66));
            Assert.True(EniripsaTacticalRules.GetEnemyCenteredHealBonus(25858, 66) >= 99d);
        }

        [Fact]
        public void CurrentControlSpells_AreExcludedFromGenericAllyHealRouting()
        {
            var policy = ReadWorldServerPolicySource();
            var selectStart = policy.IndexOf("public override IEnumerable<FightActor> SelectActorTargets", StringComparison.Ordinal);
            var rejectStart = policy.IndexOf("public override bool TryRejectCandidate", StringComparison.Ordinal);

            Assert.True(selectStart >= 0 && rejectStart > selectStart);
            var targetSelection = policy.Substring(selectStart, rejectStart - selectStart);

            Assert.Contains("!ControlSpells.Contains(spellId)", targetSelection);
            Assert.Contains("new HashSet<int> { 13175, 25832, 25746, 25747, 25748, 25749 }", policy);
        }

        [Theory]
        [InlineData(25743, true)]
        [InlineData(25874, true)]
        [InlineData(25742, false)]
        [InlineData(25744, false)]
        public void HealRiders_KeepTheirActorOrCellTargetContract(int spellId, bool actorTargeted)
        {
            Assert.Equal(
                actorTargeted,
                EniripsaAdventurerPolicy.IsActorTargetedRiderSpell(spellId));

            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");

            Assert.Contains("IsActorTargetedRiderSpell(facts.SpellId)", planner);
        }

        [Fact]
        public void ActorTargetedHealRider_RequiresARealWoundedAlly()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 25743,
                IsHeal = true
            };

            Assert.False(
                EniripsaAdventurerPolicy.HasMeaningfulActorTargetedHeal(
                    candidate,
                    context.Fighter,
                    context.Fighter));
        }

        [Fact]
        public void ActorTargetedHealRider_AcceptsAWoundedCaster()
        {
            var caster = CreateActor(600, 1000);
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Water);
            SetContextProperty(context, "Fighter", caster);
            var candidate = new AdventurerCandidate
            {
                SpellId = 25743,
                IsHeal = true,
                Target = caster
            };

            Assert.True(
                EniripsaAdventurerPolicy.HasMeaningfulActorTargetedHeal(
                    candidate,
                    caster,
                    caster));
        }

        [Fact]
        public void FireDrainZones_Follow273Shapes()
        {
            Assert.Equal(2, EniripsaTacticalRules.GetFireZoneRadius(25858));
            Assert.Equal(1, EniripsaTacticalRules.GetFireZoneRadius(25860));
            Assert.Equal(3, EniripsaTacticalRules.GetFireZoneRadius(25862));
            Assert.Equal(0, EniripsaTacticalRules.GetFireZoneRadius(25856));
        }

        private static string ReadWorldServerPolicySource()
        {
            return ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EniripsaAdventurerPolicy.cs");
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                System.Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = System.IO.Path.Combine(
                    directory.FullName,
                    System.IO.Path.Combine(pathParts));
                if (System.IO.File.Exists(path))
                    return System.IO.File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new System.IO.FileNotFoundException(System.IO.Path.Combine(parts));
        }

        private static CompanionActor CreateActor(int lifePoints, int maxLifePoints)
        {
            var actor = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            actor.CompanionStats = new StatsFields(actor);
            actor.CompanionStats.Fields.Add(
                PlayerFields.Vitality,
                new StatsData(actor, PlayerFields.Vitality, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.Health,
                new StatsHealth(actor, maxLifePoints, maxLifePoints - lifePoints));
            return actor;
        }

        private static void SetContextProperty(AdventurerContext context, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }

        [Fact]
        public void MotAlternatif_PointShape_DoesNotSearchNeighborCells()
        {
            var semantic = new SpellSemantic
            {
                ZoneShape = SpellShapeEnum.P,
                ZoneSize = 1
            };

            Assert.False(AdventurerPlanner.UsesAreaCastCellSearch(semantic));

            semantic.HasNonPointZone = true;
            Assert.True(AdventurerPlanner.UsesAreaCastCellSearch(semantic));

            semantic.HasNonPointZone = false;
            semantic.ZoneShape = SpellShapeEnum.X;
            Assert.True(AdventurerPlanner.UsesAreaCastCellSearch(semantic));
        }

        [Fact]
        public void CurrentDirectHeal_FullTarget_RequiresRuntimeReplan()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Fire);
            var actions = new AdventurerActions(context, new[] { 25743 }, new[] { 25743 });
            var candidate = new AdventurerCandidate
            {
                SpellId = 25743,
                IsHeal = true,
                IsDamage = false,
                TargetLifePoints = 339,
                TargetMaxLifePoints = 339
            };

            Assert.False(actions.CanExecutePlannedCandidate(candidate, out var fullReason));
            Assert.Equal("heal target is already full hp", fullReason);

            candidate.TargetLifePoints = 274;
            var plan = new AdventurerTurnPlan(
                null,
                new[] { candidate, candidate },
                6,
                0,
                1d);
            var result = new AdventurerTurnPlanExecutor().Execute(
                plan,
                cell => true,
                current =>
                {
                    current.TargetLifePoints = current.TargetMaxLifePoints;
                    return true;
                },
                canExecute: current => actions.CanExecutePlannedCandidate(current, out _));

            Assert.True(result.ReplanRequired);
            Assert.Equal(1, result.ExecutedActionCount);
            Assert.Equal(AdventurerTurnPlanExecutionOutcome.RuntimeRejected, result.Outcome);

            candidate.IsDamage = true;
            Assert.True(actions.CanExecutePlannedCandidate(candidate, out _));
        }

        [Fact]
        public void MotDePrevention_ShieldIsAnImmediateProtection_NotASetup()
        {
            var prevention = new SpellSemantic
            {
                Capabilities = SpellCapability.BuffsShield | SpellCapability.TriggerBuff
            };

            Assert.False(AdventurerPlanner.IsSpecialSetup(prevention, directDamage: false));

            prevention.Capabilities = SpellCapability.TriggerBuff;
            Assert.True(AdventurerPlanner.IsSpecialSetup(prevention, directDamage: false));
        }

        [Fact]
        public void CurrentShieldSemantic_SurvivesTheDamageEngagementFilter()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Eniripsa,
                AdventurerElement.Air);
            var candidate = new AdventurerCandidate
            {
                SpellId = 25875,
                Semantic = new SpellSemantic
                {
                    Capabilities = SpellCapability.BuffsShield | SpellCapability.TriggerBuff
                },
                TargetLifePoints = 30,
                TargetMaxLifePoints = 100
            };

            Assert.True(AdventurerPlanner.IsBreedPressureSetup(context, candidate));

            candidate.TargetLifePoints = 70;
            Assert.False(AdventurerPlanner.IsBreedPressureSetup(context, candidate));
        }
    }
}

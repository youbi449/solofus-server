using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class XelorTemporalShieldPolicyTests
    {
        private const int TemporalShieldSpellId = 13297;

        [Fact]
        public void PolicyRejectsTemporalShieldWithoutThreatAndAcceptsItWithOne()
        {
            var policy = new XelorAdventurerPolicy();
            var caster = CreateActor(10, 4, 4);
            var ally = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = CreateContext(caster, new[] { caster, ally }, new[] { enemy });
            var threatened = TemporalShieldCandidate(ally);

            string reason;
            Assert.False(policy.TryRejectCandidate(context, threatened, out reason));
            Assert.True(threatened.MechanicPayoffEvaluated);
            Assert.True(threatened.FollowUpScore > 0d);

            var safeAlly = CreateActor(40, 12, 10);
            SetContextProperty(context, "Allies", new List<FightActor> { caster, safeAlly });
            Assert.True(policy.TryRejectCandidate(context, TemporalShieldCandidate(safeAlly), out reason));
            Assert.Contains("contact threat", reason);
        }

        [Fact]
        public void PolicySelectsAlliesForTemporalShieldTargeting()
        {
            var policy = new XelorAdventurerPolicy();
            var caster = CreateActor(10, 4, 4);
            var ally = CreateActor(20, 5, 4);
            var enemy = CreateActor(30, 6, 4);
            var context = CreateContext(caster, new[] { caster, ally }, new[] { enemy });

            var targets = policy.SelectActorTargets(
                context,
                TemporalShieldSpellId,
                new SpellSemantic())?.ToList();

            Assert.NotNull(targets);
            Assert.Contains(caster, targets);
            Assert.Contains(ally, targets);
        }

        private static AdventurerCandidate TemporalShieldCandidate(FightActor target)
        {
            return new AdventurerCandidate
            {
                SpellId = TemporalShieldSpellId,
                ApCost = 3,
                Target = target,
                CastCell = target.Cell
            };
        }

        private static AdventurerContext CreateContext(
            CompanionActor caster,
            IEnumerable<FightActor> allies,
            IEnumerable<FightActor> enemies)
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Xelor,
                AdventurerElement.Air);
            SetContextProperty(context, "Fighter", caster);
            SetContextProperty(context, "Allies", allies.ToList());
            SetContextProperty(context, "Enemies", enemies.ToList());
            return context;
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
            typeof(FightActor)
                .GetField("m_buffList", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(actor, new List<Buff>());
            typeof(CompanionActor)
                .GetProperty("Position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(
                    actor,
                    new ObjectPosition(null, new Cell(9) { Id = new MapPoint(x, y).CellId }),
                    null);
            return actor;
        }

        private static void SetContextProperty(AdventurerContext context, string name, object value)
        {
            typeof(AdventurerContext)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, value, null);
        }
    }
}

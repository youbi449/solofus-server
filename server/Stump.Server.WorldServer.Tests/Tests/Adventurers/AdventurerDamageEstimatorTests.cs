using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Threading;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerDamageEstimatorTests
    {
        private static int s_actorId;

        [Fact]
        public void Estimate_WithoutCasterKeepsTheRawSemanticDamage()
        {
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Fire, Min = 10, Max = 20 });

            Assert.Equal(15, AdventurerDamageEstimator.Estimate(semantic, null, null));
        }

        [Fact]
        public void Estimate_WithoutDamageEffectsKeepsZero()
        {
            var semantic = new SpellSemantic();

            Assert.Equal(0, AdventurerDamageEstimator.Estimate(semantic, null, null));
        }

        [Fact]
        public void Estimate_PercentCasterLifeDamageUsesLiveLife()
        {
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Neutral,
                Min = 20,
                Max = 20,
                IsPercent = true
            });
            var caster = CreateActor(800, 1000);

            Assert.Equal(160, AdventurerDamageEstimator.Estimate(semantic, caster, null));
        }

        [Fact]
        public void ScaleWithCasterStats_AppliesTheElementStat()
        {
            var stats = CreateStats(
                new KeyValuePair<PlayerFields, int>(PlayerFields.Intelligence, 100));

            Assert.Equal(40d, AdventurerDamageEstimator.ScaleWithCasterStats(20, ElementType.Fire, stats));
        }

        [Fact]
        public void ScaleWithCasterStats_UsesTheMatchingElementStatOnly()
        {
            var stats = CreateStats(
                new KeyValuePair<PlayerFields, int>(PlayerFields.Chance, 50));

            Assert.Equal(15d, AdventurerDamageEstimator.ScaleWithCasterStats(10, ElementType.Water, stats));
            Assert.Equal(10d, AdventurerDamageEstimator.ScaleWithCasterStats(10, ElementType.Fire, stats));
        }

        [Fact]
        public void ScaleWithCasterStats_AddsPercentAndFlatBonuses()
        {
            var stats = CreateStats(
                new KeyValuePair<PlayerFields, int>(PlayerFields.Intelligence, 100),
                new KeyValuePair<PlayerFields, int>(PlayerFields.DamageBonusPercent, 10),
                new KeyValuePair<PlayerFields, int>(PlayerFields.DamageBonus, 5),
                new KeyValuePair<PlayerFields, int>(PlayerFields.FireDamageBonus, 3),
                new KeyValuePair<PlayerFields, int>(PlayerFields.MagicDamage, 2));

            // 20 * (100 + 100 + 10) / 100 + (5 + 3 + 2) = 42 + 10
            Assert.Equal(52d, AdventurerDamageEstimator.ScaleWithCasterStats(20, ElementType.Fire, stats));
        }

        [Fact]
        public void ScaleWithCasterStats_AddsProjectedPowerToExistingStatsOnce()
        {
            var stats = CreateStats(
                new KeyValuePair<PlayerFields, int>(PlayerFields.Strength, 1000));

            Assert.Equal(
                260d,
                AdventurerDamageEstimator.ScaleWithCasterStats(
                    20,
                    ElementType.Earth,
                    stats,
                    additionalDamageBonusPercent: 200));
        }

        [Fact]
        public void ScaleWithCasterStats_AppliesMultiplicatorAndSpellDonePercent()
        {
            var stats = CreateStats(
                new KeyValuePair<PlayerFields, int>(PlayerFields.DamageMultiplicator, 10),
                new KeyValuePair<PlayerFields, int>(PlayerFields.SpellDamageDonePercent, 20));

            // 10 * 1.1 * 1.2
            Assert.Equal(13.2d, AdventurerDamageEstimator.ScaleWithCasterStats(10, ElementType.Air, stats), 3);
        }

        [Fact]
        public void ScaleWithCasterStats_ToleratesMissingStatFields()
        {
            var stats = CreateStats();

            Assert.Equal(10d, AdventurerDamageEstimator.ScaleWithCasterStats(10, ElementType.Neutral, stats));
        }

        private static StatsFields CreateStats(params KeyValuePair<PlayerFields, int>[] values)
        {
            var owner = new StubStatsOwner();
            var stats = new StatsFields(owner);
            owner.Stats = stats;
            foreach (var pair in values)
                stats.Fields[pair.Key] = new StatsData(owner, pair.Key, pair.Value);

            return stats;
        }

        private static CompanionActor CreateActor(int lifePoints, int maxLifePoints)
        {
            var actor = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            actor.FighterId = Interlocked.Increment(ref s_actorId);
            actor.CompanionStats = new StatsFields(actor);
            actor.CompanionStats.Fields.Add(
                PlayerFields.Vitality,
                new StatsData(actor, PlayerFields.Vitality, 0));
            actor.CompanionStats.Fields.Add(
                PlayerFields.Health,
                new StatsHealth(actor, maxLifePoints, maxLifePoints - lifePoints));
            return actor;
        }

        private sealed class StubStatsOwner : IStatsOwner
        {
            public StatsFields Stats { get; set; }
        }
    }
}

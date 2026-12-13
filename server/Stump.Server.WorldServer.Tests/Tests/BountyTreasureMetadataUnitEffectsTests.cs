using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// Guards the per-chest bookkeeping that "utilisation multiple" depends on.
    /// Each opened treasure consumes exactly one unit of hidden zone metadata,
    /// so a multi-use must read and remove one unit per use
    /// (TreasureChestItem.UseItem loops GetFirstUnitEffects + RemoveFirstUnitEffects).
    /// </summary>
    public class BountyTreasureMetadataUnitEffectsTests
    {
        [Fact]
        public void GetFirstUnitEffects_ReturnsOnlyTheFirstChestMetadata()
        {
            var stack = BountyTreasureMetadata.MergeUnitEffects(Unit(45, 101, 20), Unit(46, 102, 60), 2);

            var first = BountyTreasureMetadata.GetFirstUnitEffects(stack);

            Assert.Equal(45, BountyTreasureMetadata.TryGetAreaId(first));
            Assert.Equal(101, BountyTreasureMetadata.TryGetSubAreaId(first));
            Assert.Equal(20, BountyTreasureMetadata.TryGetZoneLevel(first));
        }

        [Fact]
        public void RemoveFirstUnitEffects_ConsumesExactlyOneUnitPerUse()
        {
            // One unit for area 45 plus two units for area 46 = three chests.
            var remaining = BountyTreasureMetadata.MergeUnitEffects(Unit(45, 101, 20), Unit(46, 102, 60), 2);
            var areas = new List<int?>();

            for (var use = 0; use < 3; use++)
            {
                var unit = BountyTreasureMetadata.GetFirstUnitEffects(remaining);
                areas.Add(BountyTreasureMetadata.TryGetAreaId(unit));
                remaining = BountyTreasureMetadata.RemoveFirstUnitEffects(remaining, 1);
            }

            Assert.Equal(new int?[] { 45, 46, 46 }, areas);
            Assert.Empty(remaining);
        }

        [Fact]
        public void RepeatUnitEffects_MultipliesTheUnitWithoutLosingMetadata()
        {
            var unit = Unit(45, 101, 20, 5225);

            var stack = BountyTreasureMetadata.RepeatUnitEffects(unit, 2);

            Assert.Equal(unit.Count * 2, stack.Count);
            Assert.Equal(new[] { 5225 }, BountyTreasureMetadata.TryGetTargets(stack));
            Assert.Empty(BountyTreasureMetadata.RemoveFirstUnitEffects(stack, 2));
        }

        [Fact]
        public void RemoveFirstUnitEffects_OnEmptyStack_DoesNotThrow()
        {
            Assert.Empty(BountyTreasureMetadata.RemoveFirstUnitEffects(new List<EffectBase>(), 3));
        }

        private static List<EffectBase> Unit(int areaId, int subAreaId, int zoneLevel, params int[] monsterIds)
        {
            var effects = new List<EffectBase>
            {
                Hidden("BountyArea:" + areaId),
                Hidden("BountySubArea:" + subAreaId),
                Hidden("BountyZoneLevel:" + zoneLevel)
            };

            var targets = BountyTreasureMetadata.BuildTargetsEffect(monsterIds);
            if (targets != null)
                effects.Add(targets);

            return effects;
        }

        private static EffectString Hidden(string value)
        {
            return new EffectString(EffectsEnum.Effect_Seek, value)
            {
                Hidden = true
            };
        }
    }
}

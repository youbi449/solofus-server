using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Formulas;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public class RectangleSpellZoneTests
    {
        [Fact]
        public void RectangleShape_UsesClientAsciiCodeAndSecondSizeParameter()
        {
            Assert.Equal(82, (int)SpellShapeEnum.R);
            Assert.True(FightFormulas.HasMinSize(SpellShapeEnum.R));
        }

        [Fact]
        public void EffectRawZone_R1_3_0_0_PreservesWidthAndDepth()
        {
            var effect = (EffectBase)FormatterServices.GetUninitializedObject(typeof(EffectBase));
            var parse = typeof(EffectBase).GetMethod("ParseRawZone", BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(parse);
            parse.Invoke(effect, new object[] { "R1,3,0,0" });

            Assert.Equal(SpellShapeEnum.R, effect.ZoneShape);
            Assert.Equal((uint)1, effect.ZoneSize);
            Assert.Equal((uint)3, effect.ZoneMinSize);
            Assert.Equal(0, effect.ZoneEfficiencyPercent);
            Assert.Equal(0, effect.ZoneMaxEfficiency);
        }

        [Fact]
        public void ItemTypeRawZone_R1_3_0_0_PreservesWidthAndDepth()
        {
            var itemType = new ItemTypeRecord();
            var parse = typeof(ItemTypeRecord).GetMethod("ParseRawZone", BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(parse);
            parse.Invoke(itemType, new object[] { "R1,3,0,0" });

            Assert.Equal(SpellShapeEnum.R, itemType.ZoneShape);
            Assert.Equal((uint)1, itemType.ZoneSize);
            Assert.Equal((uint)3, itemType.ZoneMinSize);
            Assert.Equal((uint)0, itemType.ZoneEfficiencyPercent);
            Assert.Equal((uint)0, itemType.ZoneMaxEfficiency);
        }

        [Fact]
        public void Zone_R1_3_ProducesClientRectangleInsteadOfCrossFallback()
        {
            var map = CreateSyntheticMap();
            var targetCell = map.Cells[244];
            var zone = new Zone(
                SpellShapeEnum.R,
                radius: 1,
                minRadius: 3,
                direction: DirectionsEnum.DIRECTION_SOUTH_EAST,
                efficiencyMalus: 0,
                maxEfficiency: 0);

            var rectangle = Assert.IsType<Rectangle>(zone.Shape);
            Assert.Equal((uint)12, rectangle.Surface);

            var actual = zone.GetCells(targetCell, map)
                .Select(cell => (int)cell.Id)
                .OrderBy(id => id)
                .ToArray();
            var expected = new[] { 231, 244, 245, 258, 259, 260, 272, 273, 274, 287, 288, 301 };

            Assert.Equal(expected, actual);
        }

        private static Map CreateSyntheticMap()
        {
            var record = new MapRecord { Version = 9 };
            var cells = Enumerable.Range(0, (int)MapPoint.MapSize)
                .Select(id => new Cell(9) { Id = (short)id })
                .ToArray();

            var cellsSetter = typeof(MapRecord)
                .GetProperty("Cells", BindingFlags.Instance | BindingFlags.Public)
                ?.GetSetMethod(true);
            Assert.NotNull(cellsSetter);
            cellsSetter.Invoke(record, new object[] { cells });

            var map = (Map)FormatterServices.GetUninitializedObject(typeof(Map));
            var recordSetter = typeof(Map)
                .GetProperty("Record", BindingFlags.Instance | BindingFlags.Public)
                ?.GetSetMethod(true);
            Assert.NotNull(recordSetter);
            recordSetter.Invoke(map, new object[] { record });
            return map;
        }
    }
}

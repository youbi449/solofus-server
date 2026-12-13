using System.Collections.Generic;
using Stump.Server.WorldServer.Game.Interactives;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Harvest
{
    public sealed class HarvestMapIndexTests
    {
        [Fact]
        public void Flatten_GroupsNodesByItemAndWorldCell()
        {
            var coords = HarvestMapIndex.Flatten(new[]
            {
                new HarvestMapIndex.Occurrence(421, 1, 5, -2),
                new HarvestMapIndex.Occurrence(421, 1, 5, -2),
                new HarvestMapIndex.Occurrence(421, 1, 6, 0),
                new HarvestMapIndex.Occurrence(421, 2, 0, 0),
                new HarvestMapIndex.Occurrence(16461, 1, 5, -2)
            });

            Assert.Equal(2, coords.Count);
            Assert.Equal(2, GetQuantity(coords[421], 1, 5, -2));
            Assert.Equal(1, GetQuantity(coords[421], 1, 6, 0));
            Assert.Equal(1, GetQuantity(coords[421], 2, 0, 0));
            Assert.Equal(12, coords[421].Length);
            Assert.Equal(1, GetQuantity(coords[16461], 1, 5, -2));
            Assert.Equal(4, coords[16461].Length);
        }

        [Fact]
        public void Flatten_IgnoresEmptyInput()
        {
            var coords = HarvestMapIndex.Flatten(new List<HarvestMapIndex.Occurrence>());

            Assert.Empty(coords);
        }

        [Fact]
        public void SelectHarvestItemIds_KeepsHighestLevelSkillOnly()
        {
            var itemIds = HarvestMapIndex.SelectHarvestItemIds(new[]
            {
                new HarvestMapIndex.HarvestSkill(421, 1),
                new HarvestMapIndex.HarvestSkill(423, 80)
            });

            Assert.Equal(new[] { 423 }, itemIds);
        }

        [Fact]
        public void SelectHarvestItemIds_KeepsSingleSkill()
        {
            var itemIds = HarvestMapIndex.SelectHarvestItemIds(new[]
            {
                new HarvestMapIndex.HarvestSkill(421, 1)
            });

            Assert.Equal(new[] { 421 }, itemIds);
        }

        [Fact]
        public void SelectHarvestItemIds_KeepsTiedHighestLevelSkills()
        {
            var itemIds = HarvestMapIndex.SelectHarvestItemIds(new[]
            {
                new HarvestMapIndex.HarvestSkill(537, 1),
                new HarvestMapIndex.HarvestSkill(15530, 1)
            });

            Assert.Equal(new[] { 537, 15530 }, itemIds);
        }

        private static int GetQuantity(int[] coords, int worldMap, int x, int y)
        {
            for (var i = 0; i < coords.Length; i += 4)
            {
                if (coords[i] == worldMap && coords[i + 1] == x && coords[i + 2] == y)
                    return coords[i + 3];
            }

            return 0;
        }
    }
}

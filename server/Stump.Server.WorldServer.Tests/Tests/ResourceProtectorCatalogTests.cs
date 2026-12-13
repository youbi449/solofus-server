using Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ResourceProtectorCatalogTests
    {
        [Fact]
        public void Catalog_CoversAllSeventyNineExistingResourceProtectors()
        {
            Assert.Equal(79, ResourceProtectorCatalog.Count);
        }

        [Theory]
        [InlineData(289, 684, 7941)]
        [InlineData(11107, 2842, 11112)]
        [InlineData(1782, 726, 7982)]
        [InlineData(17995, 4485, 18062)]
        public void KnownResource_ResolvesItsMatchingProtectorAndBag(int resourceId, int protectorId, int bagId)
        {
            var definition = ResourceProtectorCatalog.Get(resourceId);

            Assert.NotNull(definition);
            Assert.Equal(protectorId, definition.ProtectorMonsterId);
            Assert.Equal(bagId, definition.BagItemId);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(20, 1)]
        [InlineData(21, 2)]
        [InlineData(40, 2)]
        [InlineData(41, 3)]
        [InlineData(60, 3)]
        [InlineData(61, 4)]
        [InlineData(80, 4)]
        [InlineData(81, 5)]
        [InlineData(200, 5)]
        public void JobLevel_ResolvesProtectorGrade(int jobLevel, int expectedGrade)
        {
            Assert.Equal(expectedGrade, ResourceProtectorCatalog.GetGrade(jobLevel));
        }

        [Theory]
        [InlineData(289, 20)]
        [InlineData(11107, 20)]
        [InlineData(1782, 20)]
        public void Resource_UsesTheConfiguredAppearanceRate(int resourceId, int expectedOneIn)
        {
            Assert.Equal(expectedOneIn, ResourceProtectorCatalog.GetAppearanceOneIn(resourceId));
        }

        [Theory]
        [InlineData(7941, 289)]
        [InlineData(11112, 11107)]
        [InlineData(18062, 17995)]
        public void Bag_ContainsTheMatchingResource(int bagItemId, int resourceItemId)
        {
            int resolvedResourceItemId;

            Assert.True(ResourceProtectorCatalog.TryGetResourceForBag(bagItemId, out resolvedResourceItemId));
            Assert.Equal(resourceItemId, resolvedResourceItemId);
        }
    }
}

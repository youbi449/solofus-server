using System;
using System.Collections.Generic;
using System.IO;
using Stump.Server.WorldServer.Game.Maps;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ClientMapCatalogTests
    {
        private static readonly int[] LegacyZaapMapIds =
        {
            8991, 12054, 13605, 15153, 15654, 144419, 147768
        };

        [Fact]
        public void Catalog_ExcludesLegacyMapsThatThe273ClientCannotRender()
        {
            var catalog = ReadCatalog();

            foreach (var mapId in LegacyZaapMapIds)
                Assert.DoesNotContain(mapId, catalog);
        }

        [Fact]
        public void Catalog_KeepsMapsShippedByThe273Client()
        {
            var catalog = ReadCatalog();

            Assert.Contains(154642, catalog);
            Assert.Contains(191105026, catalog);
            Assert.Contains(5506048, catalog);
        }

        [Fact]
        public void Filter_RejectsMapsAbsentFromTheCatalog()
        {
            var catalog = new HashSet<int> { 154642 };

            Assert.True(ClientMapCatalog.IsClientCompatible(catalog, 154642));
            Assert.False(ClientMapCatalog.IsClientCompatible(catalog, 8991));
        }

        [Fact]
        public void Filter_FailsOpenWhenCatalogIsMissing()
        {
            Assert.True(ClientMapCatalog.IsClientCompatible(new HashSet<int>(), 8991));
        }

        [Fact]
        public void ZaapSkill_OnlyOffersClientCompatibleDestinations()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/Interactives/Skills/SkillZaapTeleport.cs");

            Assert.Contains("ClientMapCatalog.IsClientCompatible(destination.Id)", source);
        }

        [Fact]
        public void ZaapiDialog_OnlyOffersClientCompatibleDestinations()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/Dialogs/Interactives/ZaapiDialog.cs");

            Assert.Contains("ClientMapCatalog.IsClientCompatible(map.Id)", source);
        }

        private static HashSet<int> ReadCatalog()
        {
            var content = ReadRepositoryFile("server/stump.server.worldserver/resources/map_ids_273.txt");
            var catalog = new HashSet<int>();

            foreach (var line in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                catalog.Add(int.Parse(line.Trim()));

            return catalog;
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}

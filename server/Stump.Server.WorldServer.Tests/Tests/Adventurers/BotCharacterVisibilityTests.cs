using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class BotCharacterVisibilityTests
    {
        [Fact]
        public void Adventurers_AreVisibleToOtherPlayersOnTheSameMap()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/actors/RolePlay/Characters/BotCharacter.cs");

            Assert.Contains("return base.CanBeSee(byObj) && !Invisible;", source);
            Assert.DoesNotContain("return character == m_owner", source, StringComparison.Ordinal);
        }

        [Fact]
        public void MapFollow_UsesPlacementModuleInsteadOfOwnerEndCell()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/actors/RolePlay/Characters/BotCharacter.cs");

            Assert.Contains("AdventurerMapFollowPlacement.ResolveCrownCell", source);
            Assert.Contains("AdventurerMapFollowPlacement.ResolveBattalionCell", source);
            Assert.Contains("OnOwnerStopMoving", source);
            Assert.DoesNotContain("FindPath(Cell.Id, path.EndCell.Id, true)", source);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var path = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(relativePath);
        }
    }
}

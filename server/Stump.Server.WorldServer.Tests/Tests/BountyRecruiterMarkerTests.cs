using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class BountyRecruiterMarkerTests
    {
        [Fact]
        public void RecruiterMarker_RemainsVisibleWithoutAvailableContracts()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/actors/RolePlay/Npcs/Npc.cs");
            var start = source.IndexOf("private void TryAddBountyBoardMarker", StringComparison.Ordinal);
            var end = source.IndexOf("private static QuestLifecycleStage", start, StringComparison.Ordinal);
            var method = source.Substring(start, end - start);

            Assert.Contains("BountyBoardQuestMarker.EnsureOverlay(character.Client);", method);
            Assert.DoesNotContain("HasAvailableContracts", method, StringComparison.Ordinal);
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

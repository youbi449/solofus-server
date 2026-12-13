using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class AdventurerManagerLifecycleTests
    {
        [Fact]
        public void AddAdventurerToMap_DoesNotEnterSynchronouslyAfterACrossMapTeleport()
        {
            var manager = ReadWorldServerFile("Game", "Adventurers", "AdventurerManager.cs");

            // A cross-map Teleport already queues the actor registration in the
            // destination map context; a synchronous Enter on top adds the
            // actor twice ("Map already contains actor").
            Assert.Contains("var wasOnSameMap = adventurer.Map == map;", manager);
            Assert.Contains("if (wasOnSameMap && !wasRegistered && !map.IsActor(adventurer))", manager);
            Assert.DoesNotContain("Teleport does not enter the actor when source and destination maps are the same.", manager);
        }

        [Fact]
        public void RemoveAdventurerFromMap_OnlyLeavesRegistriesThatContainTheActor()
        {
            var manager = ReadWorldServerFile("Game", "Adventurers", "AdventurerManager.cs");

            Assert.Contains("adventurer.Map != null && adventurer.Map.IsActor(adventurer)", manager);
            Assert.Contains("if (adventurer.IsInWorld)", manager);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}

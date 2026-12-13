using System;
using System.IO;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class AdventurerTurnMemoryTests
    {
        [Fact]
        public void BeginTurn_KeepsThePreviousTargetAcrossTurns()
        {
            var memory = new AdventurerTurnMemory();

            memory.BeginTurn(100);
            Assert.Null(memory.PreviousTargetId);

            memory.BeginTurn(100);
            Assert.Equal(100, memory.PreviousTargetId.Value);

            memory.BeginTurn(200);
            Assert.Equal(100, memory.PreviousTargetId.Value);
        }

        [Fact]
        public void HostileZoneCells_StartsEmptyWithoutABoard()
        {
            var memory = new AdventurerTurnMemory();

            Assert.Empty(memory.HostileZoneCells);
        }

        [Fact]
        public void Planner_UsesRealTacticalZoneProjectionAndTargetMemory()
        {
            var planner = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");
            var brain = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerBrain.cs");
            var zones = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Teamwork", "AdventurerTacticalZoneEvaluator.cs");

            Assert.Contains("AdventurerTacticalZoneEvaluator.Evaluate(ctx, candidate)", planner);
            Assert.Contains("ProjectTargetPath(context, candidate, movedEnemy, movement)", zones);
            Assert.Contains("ProjectCasterPath(context, candidate, movement)", zones);
            Assert.Contains("trigger.Caster.Team == context.Fighter.Team", zones);
            Assert.Contains("memory.PreviousTargetId.Value == target.Id", planner);
            Assert.Contains("turnMemory.RefreshZonesFromBoard(ctx)", brain);
            Assert.Contains("turnMemory.BeginTurn(tacticalTarget?.Id)", brain);
        }

        [Fact]
        public void RuntimeBoardReadsUseStableSnapshots()
        {
            var context = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerContext.cs");
            var memory = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerTurnMemory.cs");

            Assert.Contains("GetAllFighters()", context);
            Assert.Contains(".ToArray()", context);
            Assert.Contains("fight.GetTriggers()", memory);
            Assert.Contains(".ToArray()", memory);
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

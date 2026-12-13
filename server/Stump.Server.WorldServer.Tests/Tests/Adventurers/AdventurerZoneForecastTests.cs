using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class AdventurerZoneForecastTests
    {
        [Fact]
        public void GlyphScoring_CountsFutureEntrantsAndLockedAllies()
        {
            var forecast = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerZoneForecast.cs");
            var policy = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "FecaAdventurerPolicy.cs");
            var advisor = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "FecaGlyphAdvisor.cs");
            var evaluator = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerUtilityPayoffEvaluator.cs");

            Assert.Contains("CountEnemiesAbleToEnterZone", forecast);
            Assert.Contains("CountAlliesLockedInZone", forecast);
            Assert.Contains("PassedActors", forecast);

            Assert.Contains("AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, point, 2) * 0.5d", policy);
            Assert.Contains("AdventurerZoneForecast.CountAlliesLockedInZone(ctx, point, 2)", policy);
            Assert.Contains("AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, point, 2) * 0.5d", advisor);
            Assert.Contains("AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, new MapPoint(candidate.CastCell), 2) > 0", evaluator);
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

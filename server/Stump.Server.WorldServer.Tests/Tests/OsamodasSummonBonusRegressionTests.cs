using System;
using System.IO;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class OsamodasSummonBonusRegressionTests
    {
        [Theory]
        [InlineData(AdventurerElement.Air, 5789, true)]
        [InlineData(AdventurerElement.Air, 5795, false)]
        [InlineData(AdventurerElement.Earth, 5795, true)]
        [InlineData(AdventurerElement.Fire, 5799, true)]
        [InlineData(AdventurerElement.Water, 5792, true)]
        [InlineData(AdventurerElement.Unknown, 5789, false)]
        public void Bonus_IsLimitedToTheDominantSummonFamily(
            AdventurerElement dominantElement, int monsterId, bool expected)
        {
            Assert.Equal(expected,
                OsamodasAdventurerPolicy.IsDominantFamilySummon(dominantElement, monsterId));
        }

        [Fact]
        public void Bonus_IsPermanentAndOnlyAppliedToCompanionSummons()
        {
            var summonedMonster = ReadWorldServerFile("game", "actors", "Fight", "SummonedMonster.cs");
            var tofuBrain = ReadWorldServerFile("AI", "Fights", "Brain", "Custom", "Summons", "Osamodas", "TofuBrain.cs");

            Assert.Contains("companion == null || companion.Breed != PlayableBreedEnum.Osamodas", summonedMonster);
            Assert.Contains("m_stats.AP.Additional += OsamodasAdventurerPolicy.CompanionDominantSummonActionPointBonus", summonedMonster);
            Assert.DoesNotContain("ANIMAL_LINK_7064", tofuBrain);
        }

        [Fact]
        public void Osamodas_DoesNotUseOffElementDamageAndFallsBackToSummonAfterFailedAttack()
        {
            var planner = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerPlanner.cs");
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "OsamodasAdventurerPolicy.cs");
            var rotation = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "OsamodasRotationBook.cs");

            Assert.Contains("osamodas off-element damage rejected", policy);
            Assert.Contains("semantic.IsSummon", planner);
            Assert.Contains("ScoreCandidate", policy);
            Assert.Contains("IsDominantFamilySummon", policy);
            Assert.Contains("PlayStandardTurn", rotation);
            Assert.DoesNotContain("TryCast", rotation);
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

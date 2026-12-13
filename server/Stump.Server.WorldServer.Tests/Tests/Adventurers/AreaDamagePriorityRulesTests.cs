using System;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class AreaDamagePriorityRulesTests
    {
        [Fact]
        public void Planner_EnumeratesNearbyCastCellsForAreaDamage()
        {
            var planner = ReadWorldServerFile("AdventurerPlanner.cs");

            Assert.Contains("SelectDamageCastCells", planner);
            Assert.Contains("UsesAreaCastCellSearch", planner);
            Assert.Contains("semantic.HasNonPointZone", planner);
            Assert.Contains("SelectDamageTargets", planner);
            Assert.DoesNotContain("MaximumAreaCastCellsPerTarget", planner);
        }

        [Fact]
        public void AreaDamageScore_UsesActualEnemiesInTheZone()
        {
            var planner = ReadWorldServerFile("AdventurerPlanner.cs");
            var actions = ReadWorldServerFile("AdventurerActions.cs");

            Assert.Contains("candidate.AreaDamageEnemyCount = actions.CountDamageZoneEnemies", planner);
            Assert.Contains("ScoreAreaDamage(candidate)", planner);
            Assert.Contains("aoe_hits=", planner);
            Assert.Contains("CountDamageZoneEnemies", actions);
        }

        [Fact]
        public void AreaDamageCandidate_KeepsItsExplicitCastCentre()
        {
            var semantic = new SpellSemantic
            {
                ZoneSize = 2,
                ZoneShape = Stump.DofusProtocol.Enums.SpellShapeEnum.O
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Fire,
                Min = 20,
                Max = 20
            });

            Assert.True(AdventurerPlanner.ShouldUseExplicitAreaCastCell(
                hasActorTarget: true,
                castCell: new Cell(0),
                semantic));
        }

        [Fact]
        public void NonAreaCandidate_DoesNotOverrideActorTargetPlanning()
        {
            Assert.False(AdventurerPlanner.ShouldUseExplicitAreaCastCell(
                hasActorTarget: true,
                castCell: new Cell(0),
                semantic: new SpellSemantic
                {
                    ZoneSize = 0,
                    ZoneShape = SpellShapeEnum.P
                }));
        }

        private static string ReadWorldServerFile(string fileName)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var path = Path.Combine(directory.FullName, "server", "stump.server.worldserver", "AI", "Fights", "Brain", "Custom", "Adventurers", fileName);
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(fileName);
        }
    }
}

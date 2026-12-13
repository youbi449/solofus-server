using System;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.Server.WorldServer.Game.Adventurers.CombatRuntime;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class CraKitingRulesTests
    {
        [Theory]
        [InlineData(1, 1, true, true)]
        [InlineData(2, 1, true, true)]
        [InlineData(2, 1, false, false)]
        [InlineData(2, 0, true, false)]
        [InlineData(3, 1, true, false)]
        [InlineData(-1, 1, true, false)]
        public void Cra_LeavesCloseContactWhileMovementRemains(
            int nearestEnemyDistance,
            int remainingMp,
            bool hasLivingEnemy,
            bool expected)
        {
            Assert.Equal(
                expected,
                CraAdventurerPolicy.ShouldForceLeaveEnemyContact(
                    nearestEnemyDistance,
                    remainingMp,
                    hasLivingEnemy));
        }

        [Fact]
        public void Cra_CloseContactCanRetryPositioningAfterAnEarlierAttempt()
        {
            Assert.False(BreedRotationBook.ShouldSkipRepeatedEndTurnPositioning(
                attempts: 1,
                requiredContactEscape: true));
        }

        [Fact]
        public void Cra_CloseContactStillRunsFinalPositioningAfterAllApWasSpent()
        {
            Assert.True(BreedRotationBook.ShouldApplyRequiredFinalPositioning(
                requiredContactEscape: true,
                remainingAp: 0,
                remainingMp: 1));
        }

        [Theory]
        [InlineData(13055)]
        [InlineData(13072)]
        [InlineData(13083)]
        [InlineData(13051)]
        public void Cra_RangeProtectionPushVariants_AreRecognizedByPolicy(int spellId)
        {
            Assert.True(CraAdventurerPolicy.IsRangeProtectionPushSpell(spellId));
        }

        [Theory]
        [InlineData(13054)]
        [InlineData(13047)]
        public void Cra_Current273RangeControlSpells_AreRecognizedByPolicy(int spellId)
        {
            Assert.True(CraAdventurerPolicy.IsRangeControlSpell(spellId));
        }

        [Theory]
        [InlineData(13084)]
        [InlineData(13056)]
        public void Cra_Current273LifestealSpells_AreRecognizedByPolicy(int spellId)
        {
            Assert.True(CraAdventurerPolicy.IsLifestealSpell(spellId));
        }

        [Theory]
        [InlineData(161)]
        [InlineData(168)]
        [InlineData(178)]
        public void Cra_Pre273RangeAndLifestealIds_AreNotPolicyRoots(int spellId)
        {
            Assert.False(CraAdventurerPolicy.IsRangeControlSpell(spellId));
            Assert.False(CraAdventurerPolicy.IsLifestealSpell(spellId));
        }

        [Fact]
        public void Cra_PolicyAndAdvisorContainNoPre273SpellIds()
        {
            var policy = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "CraAdventurerPolicy.cs");
            var advisor = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "CraBeaconAdvisor.cs");
            var obsoleteIds = new[]
            {
                102, 161, 162, 165, 166, 168, 169, 173, 175, 178,
                9302, 9303, 9305, 9308, 9313, 9314, 9318
            };

            foreach (var spellId in obsoleteIds)
            {
                Assert.DoesNotContain(spellId.ToString(), policy);
                Assert.DoesNotContain(spellId.ToString(), advisor);
            }
        }

        [Fact]
        public void RuntimeOracle_ReportsCraCloseContactWithMovementRemaining()
        {
            var run = new CombatRuntimeRun
            {
                Breed = PlayableBreedEnum.Cra,
                Element = ElementType.Air
            };
            run.Turns.Add(new CombatRuntimeTurn
            {
                ActorId = -1,
                ActorBreed = "Cra",
                ActorElement = "Air",
                Analyzed = true,
                AiExecuted = true,
                Start = State(188, 7, 4),
                End = State(188, 1, 4)
            });

            var violations = CombatRuntimeRules.FindViolations(run).ToList();

            Assert.Contains(violations, violation =>
                violation.Code == "CRA_ENDED_IN_CLOSE_CONTACT");
        }

        private static CombatRuntimeActorState State(int cellId, int ap, int mp)
        {
            return new CombatRuntimeActorState
            {
                CellId = cellId,
                Ap = ap,
                Mp = mp,
                Alive = true,
                Targets =
                {
                    new CombatRuntimeTargetState
                    {
                        Id = -2,
                        CellId = 189,
                        Alive = true
                    }
                }
            };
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

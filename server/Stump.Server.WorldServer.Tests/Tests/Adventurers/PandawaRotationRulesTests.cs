using System;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class PandawaRotationRulesTests
    {
        [Theory]
        [InlineData(PandawaMechanicAdvisor.Bombance)]
        [InlineData(PandawaMechanicAdvisor.Picole)]
        public void Both273StateToggleVariantsAreRecognized(int spellId)
        {
            Assert.True(PandawaAdventurerPolicy.IsStateToggleSpell(spellId));
        }

        [Fact]
        public void ChamrakCarryIntentKeepsTheSelectedVariantForTheThrow()
        {
            var evaluation = new PandawaTacticalEvaluation
            {
                Accepted = true,
                Kind = PandawaTacticalIntentKind.Carry,
                TargetId = 42d,
                ThrowCellId = 380,
                FollowUpSpellId = 12797,
                SelectedDamage = 500d,
                Advantage = 100d
            };
            var sequence = new PandawaCarryPlan
            {
                CarrySpellId = PandawaMechanicAdvisor.Chamrak,
                TargetId = 42d,
                ThrowCellId = 380,
                CarryApCost = 1,
                ThrowApCost = 1,
                FollowUpSpellId = 12797,
                FollowUpCellId = 381,
                FollowUpApCost = 4,
                FollowUpDamage = 500d,
                IsCarryLegal = true,
                IsThrowLegal = true,
                IsThrowCellFree = true,
                IsThrowCellSafe = true
            };

            var intent = PandawaMechanicAdvisor.CreatePendingThrowIntent(evaluation, sequence);

            Assert.True(intent.Active);
            Assert.Equal(PandawaMechanicAdvisor.Chamrak, intent.CarrySpellId);
        }

        [Fact]
        public void Registry_UsesTheReplanSafePandawaAdvisor()
        {
            var advisor = AdventurerMechanicRegistry.Instance.Resolve(PlayableBreedEnum.Pandawa);

            Assert.IsType<PandawaMechanicAdvisor>(advisor);
            Assert.IsAssignableFrom<IReplanSafeMechanicAdvisor>(advisor);
        }

        [Fact]
        public void UnverifiedPandawaMechanic_IsRejectedWithoutInventingPayoff()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = PandawaMechanicAdvisor.Karcham,
                IsControl = true,
                IsSetup = true
            };

            var rejected = new PandawaAdventurerPolicy().TryRejectCandidate(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                candidate,
                out var reason);

            Assert.True(rejected);
            Assert.Equal("pandawa mechanic needs a verified tactical gain", reason);
            Assert.False(candidate.MechanicPayoffEvaluated);
        }

        [Fact]
        public void Stabilisation_IsNotAcceptedAsAnUnverifiedEnemyControl()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = PandawaMechanicAdvisor.Stabilisation,
                IsControl = true,
                TargetId = -2d
            };

            var rejected = new PandawaAdventurerPolicy().TryRejectCandidate(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Earth),
                candidate,
                out var reason);

            Assert.True(rejected);
            Assert.Equal("pandawa mechanic needs a verified tactical gain", reason);
        }

        [Fact]
        public void Ethylo_IsRejectedWhenItsDamageBranchIsStructurallyUnreachable()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 12791,
                IsDamage = true
            };

            var rejected = new PandawaAdventurerPolicy().TryRejectCandidate(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Water),
                candidate,
                out var reason);

            Assert.True(rejected);
            Assert.Equal("Pandawa Ethylo damage requires an unreachable enemy state", reason);
            Assert.True(PandawaAdventurerPolicy.IsStructurallyUnusableDamageSpell(12791));
        }

        [Fact]
        public void Ethylo_IsRejectedByTheFallbackDamageGateToo()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 12791,
                IsDamage = true
            };

            var allowed = new PandawaAdventurerPolicy().AllowsFallbackDamageChoice(
                AdventurerContext.CreateTest(PlayableBreedEnum.Pandawa, AdventurerElement.Water),
                null,
                candidate);

            Assert.False(allowed);
        }

        [Fact]
        public void RotationBook_WiresPandawaControllerIntoPlannerCollection()
        {
            var source = ReadWorldServerFile(
                "AI",
                "Fights",
                "Brain",
                "Custom",
                "Adventurers",
                "Rotations",
                "PandawaRotationBook.cs");

            Assert.Contains("PandawaAdventurerController", source);
            Assert.Contains("m_controller.PlayTurn", source);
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

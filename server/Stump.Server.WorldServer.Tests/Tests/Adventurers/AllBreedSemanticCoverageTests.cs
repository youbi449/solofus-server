using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class AllBreedSemanticCoverageTests
    {
        [Fact]
        public void EveryRegisteredBreedKeepsTheSharedSemanticPlannerInItsTurnPath()
        {
            var standardRotations = new[]
            {
                "Cra", "Ecaflip", "Eniripsa", "Enutrof", "Feca", "Forgelance", "Huppermage",
                "Iop", "Osamodas", "Roublard", "Sacrieur", "Sadida", "Sram",
                "Steamer", "Xelor"
            };
            var specializedBreeds = new[] { "Ouginak", "Pandawa", "Zobal", "Eliotrope" };
            var coveredBreeds = standardRotations.Concat(specializedBreeds).OrderBy(name => name).ToArray();
            var registry = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerScriptRegistry.cs");
            var registeredBreeds = Regex.Matches(registry, @"PlayableBreedEnum\.(\w+)")
                .Cast<Match>()
                .Select(match => match.Groups[1].Value)
                .Distinct()
                .OrderBy(name => name)
                .ToArray();

            Assert.Equal(registeredBreeds, coveredBreeds);

            foreach (var breed in standardRotations)
            {
                var rotation = ReadWorldServerFile(
                    "AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", breed + "RotationBook.cs");
                Assert.True(
                    rotation.Contains("PlayStandardTurn") || rotation.Contains("PlayPlannerTurn"),
                    $"{breed} must keep the shared semantic planner in its turn path");
            }

            var specializedOwners = new Dictionary<string, string>
            {
                { "Pandawa", "PandawaAdventurerController.cs" },
                { "Zobal", "ZobalAdventurerController.cs" }
            };

            foreach (var owner in specializedOwners)
            {
                var controller = ReadWorldServerFile(
                    "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", owner.Value);
                Assert.Contains("AdventurerSemanticActionExecutor.TryExecute", controller);
            }

            var ouginak = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "OuginakRotationBook.cs");
            Assert.Contains("PlayPlannerTurn", ouginak);
            Assert.Contains("CollectIntents(current, currentActions)", ouginak);

            var eliotrope = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Rotations", "EliotropeRotationBook.cs");
            Assert.Contains("PlayPlannerTurn", eliotrope);
            Assert.Contains("TryAct(current, currentActions)", eliotrope);
        }

        [Fact]
        public void ResidualCandidate_MustBeAcceptedAffordableAndStationary()
        {
            var candidate = new AdventurerCandidate { ApCost = 3, MovementCost = 0 };
            Assert.True(AdventurerPlanner.IsResidualSemanticCandidateEligible(candidate, 3));

            candidate.RejectionReason = "policy rejected";
            Assert.False(AdventurerPlanner.IsResidualSemanticCandidateEligible(candidate, 3));

            candidate.RejectionReason = null;
            candidate.MovementCost = 1;
            Assert.False(AdventurerPlanner.IsResidualSemanticCandidateEligible(candidate, 3));

            candidate.MovementCost = 0;
            Assert.False(AdventurerPlanner.IsResidualSemanticCandidateEligible(candidate, 2));
        }

        [Fact]
        public void SemanticExecutor_AlwaysRejectsOffElementDamage()
        {
            var offElement = new AdventurerCandidate
            {
                SpellId = 8316,
                IsDamage = true,
                EstimatedDamage = 40,
                TargetLifePoints = 100
            };
            var dominantSpells = new HashSet<int> { 8330 };

            Assert.False(AdventurerSemanticActionExecutor.IsElementallySafe(
                offElement, AdventurerElement.Air, dominantSpells));

            offElement.EstimatedDamage = 100;
            Assert.False(AdventurerSemanticActionExecutor.IsElementallySafe(
                offElement, AdventurerElement.Air, dominantSpells));

            offElement.IsDamage = false;
            Assert.True(AdventurerSemanticActionExecutor.IsElementallySafe(
                offElement, AdventurerElement.Air, dominantSpells));

            offElement.IsDamage = true;
            offElement.EstimatedDamage = 40;
            offElement.Semantic = new SpellSemantic();
            offElement.Semantic.Damages.Add(new DamageEffectSemantic { Element = ElementType.Air, Min = 40, Max = 40 });
            Assert.True(AdventurerSemanticActionExecutor.IsElementallySafe(
                offElement, AdventurerElement.Air, dominantSpells));

            Assert.True(AdventurerSemanticActionExecutor.IsElementallySafe(
                offElement, AdventurerElement.Neutral, dominantSpells));
        }

        [Fact]
        public void ConditionalDamage_RejectsAnyCurrentlyApplicableOffElement()
        {
            Assert.True(DominantElementOffensePolicy.HasOffDominantApplicableElement(
                AdventurerElement.Fire,
                new[] { AdventurerElement.Air }));
            Assert.True(DominantElementOffensePolicy.HasOffDominantApplicableElement(
                AdventurerElement.Fire,
                new[] { AdventurerElement.Fire, AdventurerElement.Air }));
            Assert.False(DominantElementOffensePolicy.HasOffDominantApplicableElement(
                AdventurerElement.Fire,
                new[] { AdventurerElement.Fire, AdventurerElement.Neutral }));
        }

        [Fact]
        public void OffElementEmergency_IsLimitedToMeleeOrUnsafeCell()
        {
            Assert.True(DominantElementOffensePolicy.ShouldAllowEmergencyOffElement(1, false));
            Assert.True(DominantElementOffensePolicy.ShouldAllowEmergencyOffElement(6, true));
            Assert.False(DominantElementOffensePolicy.ShouldAllowEmergencyOffElement(2, false));
            Assert.False(DominantElementOffensePolicy.ShouldAllowEmergencyOffElement(-1, false));
        }

        [Fact]
        public void RegisteredHybridDamageSpell_RemainsDominantDespiteAnotherSemanticOutcome()
        {
            var hybrid = new SpellSemantic();
            hybrid.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 30,
                Max = 30
            });

            Assert.False(DominantElementOffensePolicy.IsOffDominantElementDamage(
                AdventurerElement.Air,
                new[] { 109 },
                109,
                hybrid));
        }

        [Fact]
        public void AllyDamageZone_DoesNotTreatCasterAsHitByAnAlliesExceptSelfMask()
        {
            var actions = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "AdventurerActions.cs");

            Assert.Contains("CanEffectTargetSelf", actions);
            Assert.Contains("token == 'g'", actions);
            Assert.Contains("cell.Id != Fighter.Cell.Id", actions);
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

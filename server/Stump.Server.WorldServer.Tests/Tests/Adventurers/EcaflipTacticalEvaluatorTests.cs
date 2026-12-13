using System;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class EcaflipTacticalEvaluatorTests
    {
        [Theory]
        [InlineData(AdventurerElement.Fire, 12846)]
        [InlineData(AdventurerElement.Fire, 12855)]
        [InlineData(AdventurerElement.Fire, 12872)]
        [InlineData(AdventurerElement.Fire, 14310)]
        [InlineData(AdventurerElement.Fire, 14311)]
        [InlineData(AdventurerElement.Water, 12861)]
        [InlineData(AdventurerElement.Water, 12880)]
        [InlineData(AdventurerElement.Water, 29785)]
        [InlineData(AdventurerElement.Water, 12849)]
        [InlineData(AdventurerElement.Water, 12883)]
        [InlineData(AdventurerElement.Earth, 12841)]
        [InlineData(AdventurerElement.Earth, 12859)]
        [InlineData(AdventurerElement.Earth, 12847)]
        [InlineData(AdventurerElement.Earth, 12853)]
        [InlineData(AdventurerElement.Earth, 12873)]
        [InlineData(AdventurerElement.Earth, 12879)]
        [InlineData(AdventurerElement.Air, 12878)]
        [InlineData(AdventurerElement.Air, 29785)]
        [InlineData(AdventurerElement.Air, 12851)]
        [InlineData(AdventurerElement.Air, 12857)]
        [InlineData(AdventurerElement.Air, 12875)]
        public void ElementRoutes_UseCurrent273DamageSpells(AdventurerElement element, int spellId)
        {
            Assert.True(EcaflipAdventurerPolicy.IsAllowedRouteDamage(element, spellId));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 12841)]
        [InlineData(AdventurerElement.Water, 12857)]
        [InlineData(AdventurerElement.Earth, 12846)]
        [InlineData(AdventurerElement.Air, 12859)]
        public void OffElementDamage_IsNotPartOfTheDominantRoute(AdventurerElement element, int spellId)
        {
            Assert.False(EcaflipAdventurerPolicy.IsAllowedRouteDamage(element, spellId));
        }

        [Fact]
        public void RoueDeLaFortune_RequiresACurrent273LiveActorTarget()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Ecaflip, AdventurerElement.Fire);
            var candidate = new AdventurerCandidate
            {
                SpellId = 12863,
            };

            Assert.False(EcaflipRoueTargetGate.IsAllowed(context, candidate));
            Assert.False(candidate.IsSetup);
            Assert.Equal(0, candidate.PlannedFollowUpSpellId);

            candidate.SpellId = 104;
            Assert.False(EcaflipRoueTargetGate.IsAllowed(context, candidate));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire, 12881)]
        [InlineData(AdventurerElement.Fire, 29785)]
        [InlineData(AdventurerElement.Fire, 12853)]
        [InlineData(AdventurerElement.Water, 12881)]
        [InlineData(AdventurerElement.Water, 29785)]
        [InlineData(AdventurerElement.Water, 12853)]
        [InlineData(AdventurerElement.Earth, 12881)]
        [InlineData(AdventurerElement.Earth, 29785)]
        [InlineData(AdventurerElement.Earth, 12853)]
        [InlineData(AdventurerElement.Air, 12881)]
        [InlineData(AdventurerElement.Air, 29785)]
        [InlineData(AdventurerElement.Air, 12853)]
        public void AdaptiveDamageSpells_AreAvailableOnEveryElementRoute(AdventurerElement element, int spellId)
        {
            Assert.True(EcaflipAdventurerPolicy.IsAllowedRouteDamage(element, spellId));
        }

        [Fact]
        public void EcaflipSources_HaveNoOldMeasuredSetupAdapters()
        {
            var registry = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "SpecialSpellRuleRegistry.cs");
            var evaluator = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Mechanics", "EcaflipTacticalEvaluator.cs");

            Assert.DoesNotContain("AllowEcaflipMeasuredSetup", registry);
            Assert.DoesNotContain("EcaflipCriticalSetupCandidateAdapter", evaluator);
            Assert.Contains("live enemy or", evaluator);
        }

        [Fact]
        public void PolicySource_ContainsNoPre273EcaflipSpellModel()
        {
            var source = ReadWorldServerFile(
                "AI", "Fights", "Brain", "Custom", "Adventurers", "Policies", "EcaflipAdventurerPolicy.cs");

            Assert.DoesNotContain("ChanceDEcaflip", source);
            Assert.DoesNotContain("Trefle", source);
            Assert.DoesNotContain("Contrecoup", source);
            Assert.DoesNotContain("Audace", source);
            Assert.DoesNotContain(" 9325", source);
            Assert.DoesNotContain("TryRejectCriticalSetupCandidate", source);
            Assert.Contains("RoueDeLaFortune = 12863", source);
            Assert.Contains("BonnePioche = 12843", source);
            Assert.Contains("SecondeChance = 12842", source);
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

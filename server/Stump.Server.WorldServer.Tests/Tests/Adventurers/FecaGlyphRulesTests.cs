using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class FecaGlyphRulesTests
    {
        [Theory]
        [InlineData(AdventurerElement.Fire, 12985)]
        [InlineData(AdventurerElement.Water, 12990)]
        [InlineData(AdventurerElement.Earth, 12987)]
        [InlineData(AdventurerElement.Air, 12992)]
        public void MonoElementGlyphPriority_StaysOnDominantElement(
            AdventurerElement element,
            int expectedGlyph)
        {
            var priority = FecaGlyphAdvisor.GetMonoElementGlyphPriority(element).ToArray();

            Assert.NotEmpty(priority);
            Assert.Equal(expectedGlyph, priority[0]);
            Assert.DoesNotContain(13019, priority);
        }

        [Theory]
        [InlineData(13019)]
        public void MonoElementRoute_ExcludesMultiElementFecaUtilities(int spellId)
        {
            Assert.True(FecaGlyphAdvisor.IsMonoElementExcludedSpell(spellId));

            var rejected = new FecaAdventurerPolicy().TryRejectCandidate(
                null,
                new AdventurerCandidate { SpellId = spellId },
                out var reason);

            Assert.True(rejected);
            Assert.Equal("multi-element Feca utility excluded from mono-element adventurer", reason);
        }

        [Fact]
        public void SingleTargetGlyphProposal_IsKeptAsWholeTurnMechanic()
        {
            var advisor = new FecaGlyphAdvisor();

            Assert.True(advisor.ShouldUseWholeTurnProposal(
                new AdventurerCandidate
                {
                    SpellId = 12985,
                    Reason = "advisor: feca reason=glyph_control single target"
                },
                null));
        }

        [Theory]
        [InlineData(12985)]
        [InlineData(12990)]
        [InlineData(12987)]
        public void ElementalGlyphs_DoNotRequireStandaloneControlPayoff(int spellId)
        {
            Assert.False(FecaAdventurerPolicy.RequiresStandaloneControlPayoff(spellId));
        }

        [Fact]
        public void DirectPmControl_StillRequiresStandaloneControlPayoff()
        {
            Assert.True(FecaAdventurerPolicy.RequiresStandaloneControlPayoff(12993));
        }

        [Fact]
        public void MiseEnGardeTargetsCasterEvenWhenSemanticDoesNotExposeSelfTarget()
        {
            var feca = (CompanionActor)FormatterServices.GetUninitializedObject(typeof(CompanionActor));
            feca.FighterId = 42;
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Feca,
                AdventurerElement.Earth);
            typeof(AdventurerContext)
                .GetProperty("Fighter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(context, feca, null);

            var targets = new FecaAdventurerPolicy()
                .SelectActorTargets(context, 12997, new SpellSemantic())
                .ToArray();

            Assert.Same(feca, Assert.Single(targets));
        }

        [Fact]
        public void MiseEnGardeWithoutOwnedGlyphHasExplicitPolicyRejection()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Feca,
                AdventurerElement.Earth);

            var rejected = new FecaAdventurerPolicy().TryRejectCandidate(
                context,
                new AdventurerCandidate
                {
                    SpellId = 12997
                },
                out var reason);

            Assert.True(rejected);
            Assert.Equal("mise en garde needs owned glyph", reason);
        }

        [Fact]
        public void MiseEnGardeProposalIsKeptAsWholeTurnGlyphMechanic()
        {
            Assert.True(new FecaGlyphAdvisor().ShouldUseWholeTurnProposal(
                new AdventurerCandidate
                {
                    SpellId = 12997,
                    Reason = "advisor: feca reason=glyph_damage mise_en_garde owned glyph finisher",
                    MechanicPayoffScore = 40d
                },
                null));
        }

        [Theory]
        [InlineData(true, false, true)]
        [InlineData(false, false, false)]
        [InlineData(true, true, false)]
        public void MiseEnGardeUsesOwnedGlyphWithoutRequiringANewGlyphForecast(
            bool hasOwnedGlyph,
            bool hasProtectionNeed,
            bool expected)
        {
            Assert.Equal(
                expected,
                FecaAdventurerPolicy.ShouldUseMiseEnGarde(hasOwnedGlyph, hasProtectionNeed));
        }
    }
}

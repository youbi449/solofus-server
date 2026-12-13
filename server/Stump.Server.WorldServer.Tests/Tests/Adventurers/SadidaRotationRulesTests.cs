using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class SadidaRotationRulesTests
    {
        [Fact]
        public void Folle_IsAllowedAsAFirstTurnPressureOpener()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sadida, AdventurerElement.Earth);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13564,
                IsSummon = true
            };

            Assert.True(AdventurerPlanner.IsBreedPressureSetup(ctx, candidate));
        }

        [Fact]
        public void WaterSustain_IsNotAppliedWithoutARuntimeFighter()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sadida, AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13563,
                EstimatedDamage = 400,
                EstimatedHeal = 200,
                Priority = AdventurerCandidatePriority.None
            };

            var score = new SadidaAdventurerPolicy().ScoreCandidate(ctx, candidate);

            Assert.Equal(AdventurerCandidatePriority.None, candidate.Priority);
            Assert.True(score >= 0d);
        }

        [Fact]
        public void NonFireTreeAnchor_IsScoredAsClassSetup()
        {
            var ctx = AdventurerContext.CreateTest(PlayableBreedEnum.Sadida, AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13519,
                IsSummon = true
            };

            var score = new SadidaAdventurerPolicy().ScoreCandidate(ctx, candidate);

            Assert.True(score > 0d);
            Assert.Equal("tree_anchor", candidate.UtilityPayoffReason);
        }

        [Fact]
        public void Sadida_HasAClassMechanicAdvisor()
        {
            Assert.IsType<SadidaMechanicAdvisor>(
                AdventurerMechanicRegistry.Instance.Resolve(PlayableBreedEnum.Sadida));
        }

        [Theory]
        [InlineData(13564, true)]
        [InlineData(13561, true)]
        [InlineData(13567, true)]
        [InlineData(13573, true)]
        [InlineData(13578, true)]
        [InlineData(13515, false)]
        [InlineData(13526, false)]
        [InlineData(13522, false)]
        [InlineData(13523, false)]
        [InlineData(13520, false)]
        public void SacrificialTreeTransform_IsSeparatedFromFreeCellSummon(int spellId, bool expected)
        {
            Assert.Equal(expected, SadidaAdventurerPolicy.IsTreeTransformationSpell(spellId));
        }

        [Theory]
        [InlineData(13519, false, true, true)]
        [InlineData(13560, false, true, false)]
        [InlineData(13560, false, false, true)]
        [InlineData(13519, true, true, false)]
        [InlineData(13560, true, false, false)]
        public void FireTreeAnchor_IsUniqueAndStopsWhenATreeExists(
            int spellId,
            bool hasOwnedTree,
            bool knowsBasicTree,
            bool expected)
        {
            Assert.Equal(
                expected,
                SadidaAdventurerPolicy.ShouldOfferTreeAnchor(spellId, hasOwnedTree, knowsBasicTree));
        }

        [Theory]
        [InlineData(282, true)]
        [InlineData(5894, true)]
        [InlineData(114, false)]
        public void SadidaSummonIdentity_RecognizesLiveAndLegacyTreeIds(
            int monsterId,
            bool expected)
        {
            Assert.Equal(expected, SadidaSummonIdentity.IsTreeMonsterId(monsterId));
        }

        [Theory]
        [InlineData(114, true)]
        [InlineData(5896, true)]
        [InlineData(282, false)]
        public void SadidaSummonIdentity_RecognizesLiveAndLegacyFolleIds(
            int monsterId,
            bool expected)
        {
            Assert.Equal(expected, SadidaSummonIdentity.IsFolleMonsterId(monsterId));
        }
    }
}

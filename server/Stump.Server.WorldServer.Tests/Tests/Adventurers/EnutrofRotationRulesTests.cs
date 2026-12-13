using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class EnutrofRotationRulesTests
    {
        [Theory]
        [InlineData(0.35d, true, true)]
        [InlineData(0.36d, true, false)]
        [InlineData(0.20d, false, false)]
        public void SurvivalSummon_IsEmergencyOnlyForALowLifeSummon(
            double lifeRatio,
            bool isSummon,
            bool expected)
        {
            Assert.Equal(
                expected,
                EnutrofAdventurerPolicy.ShouldPrioritizeSurvivalSummon(lifeRatio, isSummon));
        }

        [Theory]
        [InlineData(13328)]
        [InlineData(13354)]
        public void SurvivalSummons_StayInThePressurePoolAgainstAFullHealthEnemy(int spellId)
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Enutrof,
                AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = spellId,
                IsSummon = true
            };

            Assert.True(AdventurerPlanner.IsBreedPressureSetup(context, candidate));
        }

        [Theory]
        [InlineData(AdventurerElement.Water)]
        [InlineData(AdventurerElement.Earth)]
        public void NonFireProfile_RejectsPelleFantomatiqueBeforePlanning(
            AdventurerElement element)
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Enutrof, element);
            var candidate = CreateDamageCandidate(49, ElementType.Fire);
            var policy = new EnutrofAdventurerPolicy();

            Assert.True(policy.TryRejectCandidate(context, candidate, out var reason));
            Assert.Equal("enutrof off-element damage rejected", reason);
            Assert.False(candidate.AllowOffDominantElement);
        }

        [Fact]
        public void FireProfile_KeepsPelleFantomatiqueAsDominantDamage()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Enutrof,
                AdventurerElement.Fire);
            var candidate = CreateDamageCandidate(49, ElementType.Fire);
            var policy = new EnutrofAdventurerPolicy();

            Assert.False(policy.TryRejectCandidate(context, candidate, out var reason));
            Assert.Null(reason);
            Assert.False(candidate.AllowOffDominantElement);
        }

        [Fact]
        public void AirProfile_UsesRegisteredLearnedDamageRoute()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Enutrof,
                AdventurerElement.Air);

            Assert.Equal(
                EnutrofTacticalEvaluator.GetAirDamageSpellIds(),
                BreedElementPriorityRegistry.GetDominantElementSpells(context));
        }

        [Fact]
        public void Maladresse_IsNotBlanketDeniedBySpecialSpellRules()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Enutrof,
                AdventurerElement.Water);
            var candidate = new AdventurerCandidate
            {
                SpellId = 13337,
                IsControl = true,
                IsDebuff = true
            };

            Assert.True(SpecialSpellRuleRegistry.Instance.Allows(context, candidate));
        }

        [Theory]
        [InlineData(AdventurerElement.Water, 51, ElementType.Water)]
        [InlineData(AdventurerElement.Earth, 43, ElementType.Earth)]
        public void DominantProfile_KeepsItsRegisteredDamage(
            AdventurerElement element,
            int spellId,
            ElementType damageElement)
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Enutrof, element);
            var candidate = CreateDamageCandidate(spellId, damageElement);
            var policy = new EnutrofAdventurerPolicy();

            Assert.False(policy.TryRejectCandidate(context, candidate, out var reason));
            Assert.Null(reason);
            Assert.False(candidate.AllowOffDominantElement);
        }

        private static AdventurerCandidate CreateDamageCandidate(
            int spellId,
            ElementType element)
        {
            var semantic = new SpellSemantic();
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = element,
                Min = 26,
                Max = 28
            });

            return new AdventurerCandidate
            {
                SpellId = spellId,
                Semantic = semantic,
                IsDamage = true,
                EstimatedDamage = 27
            };
        }
    }
}

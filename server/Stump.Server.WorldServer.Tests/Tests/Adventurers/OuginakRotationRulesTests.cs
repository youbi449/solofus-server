using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public class OuginakRotationRulesTests
    {
        [Fact]
        public void Policy_RejectsNonLethalOffElementEvenWhenGenericExceptionIsSet()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Ouginak,
                AdventurerElement.Air);
            var semantic = new SpellSemantic
            {
                SpellId = 13760,
                ApCost = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 100,
                Max = 100
            });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13760,
                Semantic = semantic,
                IsDamage = true,
                IsPortalRouted = true,
                AllowOffDominantElement = true,
                EstimatedDamage = 100,
                TargetLifePoints = 500,
                TargetMaxLifePoints = 500
            };

            var rejected = new OuginakAdventurerPolicy()
                .TryRejectCandidate(context, candidate, out var reason);

            Assert.True(rejected);
            Assert.Equal("ouginak non-lethal off-element damage rejected", reason);
        }

        [Fact]
        public void Policy_AllowsLethalOffElementAndMarksTheException()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Ouginak,
                AdventurerElement.Air);
            var semantic = new SpellSemantic
            {
                SpellId = 13760,
                ApCost = 3
            };
            semantic.Damages.Add(new DamageEffectSemantic
            {
                Element = ElementType.Water,
                Min = 100,
                Max = 100
            });
            var candidate = new AdventurerCandidate
            {
                SpellId = 13760,
                Semantic = semantic,
                IsDamage = true,
                EstimatedDamage = 100,
                TargetLifePoints = 100,
                TargetMaxLifePoints = 500
            };

            var rejected = new OuginakAdventurerPolicy()
                .TryRejectCandidate(context, candidate, out var reason);

            Assert.False(rejected);
            Assert.Null(reason);
            Assert.True(candidate.AllowOffDominantElement);
        }

        [Fact]
        public void Policy_AllowsNonLethalOffElementWhenDominantHasNoLegalPlan()
        {
            Assert.False(
                OuginakAdventurerPolicy.ShouldVetoNonLethalOffElement(
                    isLethal: false,
                    dominantLegalThisTurn: false));
            Assert.True(
                OuginakAdventurerPolicy.ShouldVetoNonLethalOffElement(
                    isLethal: false,
                    dominantLegalThisTurn: true));
            Assert.False(
                OuginakAdventurerPolicy.ShouldVetoNonLethalOffElement(
                    isLethal: true,
                    dominantLegalThisTurn: true));
        }

        [Fact]
        public void Policy_RejectsGenericMarkButKeepsControllerMark()
        {
            var context = AdventurerContext.CreateTest(
                PlayableBreedEnum.Ouginak,
                AdventurerElement.Air);
            var generated = new AdventurerCandidate { SpellId = 13748 };
            var owned = new AdventurerCandidate
            {
                SpellId = 13786,
                IntentSource = "Ouginak:controller"
            };
            var policy = new OuginakAdventurerPolicy();

            Assert.True(policy.TryRejectCandidate(context, generated, out var generatedReason));
            Assert.Equal("ouginak mark is owned by controller", generatedReason);
            Assert.False(policy.TryRejectCandidate(context, owned, out var ownedReason));
            Assert.Null(ownedReason);
        }

        [Theory]
        [InlineData(true, true, 10d)]
        [InlineData(false, true, 0d)]
        [InlineData(true, false, 0d)]
        public void Policy_KeepsPressureOnTheMarkedPrey(
            bool targetsPrey,
            bool isPressure,
            double expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerPolicy.ScorePreyLock(targetsPrey, isPressure));
        }

        [Fact]
        public void Policy_RejectsOffPreyPressureWhilePreyIsReachable()
        {
            Assert.True(OuginakAdventurerPolicy.ShouldRejectOffPreyPressure(
                candidatePressures: true,
                targetsLiveEnemy: true,
                targetHasPreyState: false,
                hasActivePrey: true,
                castCoversPrey: false,
                preyStillReachable: true));
        }

        [Theory]
        [InlineData(false, true, false, true, false, true)] // no pressure at all
        [InlineData(true, false, false, true, false, true)] // no live enemy target
        [InlineData(true, true, true, true, false, true)] // candidate already targets the prey
        [InlineData(true, true, false, false, false, true)] // no active prey
        [InlineData(true, true, false, true, true, true)] // cast zone also covers the prey
        [InlineData(true, true, false, true, false, false)] // prey out of reach for the rest of the turn
        public void Policy_AllowsOffPreyPressureOutsideTheFocusContract(
            bool candidatePressures,
            bool targetsLiveEnemy,
            bool targetHasPreyState,
            bool hasActivePrey,
            bool castCoversPrey,
            bool preyStillReachable)
        {
            Assert.False(OuginakAdventurerPolicy.ShouldRejectOffPreyPressure(
                candidatePressures,
                targetsLiveEnemy,
                targetHasPreyState,
                hasActivePrey,
                castCoversPrey,
                preyStillReachable));
        }

        [Fact]
        public void Policy_AllowsOffPreyPressureWhenPreyIsOutOfReach()
        {
            // The veto is the exact inverse of the strict focus rule: hitting
            // another target is only legal when the prey cannot be attacked
            // for the rest of the turn.
            Assert.False(OuginakAdventurerPolicy.ShouldRejectOffPreyPressure(
                candidatePressures: true,
                targetsLiveEnemy: true,
                targetHasPreyState: false,
                hasActivePrey: true,
                castCoversPrey: false,
                preyStillReachable: false));
        }

        [Fact]
        public void Controller_PrefersProieWhenBothMarksAreLegal()
        {
            Assert.Equal(13748, OuginakAdventurerController.SelectPreySpell(new[] { 13786, 13748 }));
        }

        [Fact]
        public void Controller_UsesGibierWhenProieIsNotLegal()
        {
            Assert.Equal(13786, OuginakAdventurerController.SelectPreySpell(new[] { 13786 }));
        }

        [Theory]
        [InlineData(false, true, false, true)]
        [InlineData(false, true, true, false)]
        [InlineData(true, true, false, false)]
        [InlineData(false, false, false, false)]
        public void Policy_RequiresControllerMarkBeforeAnyOtherOpeningAction(
            bool hasActivePrey,
            bool markLegal,
            bool candidateIsControllerMark,
            bool expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerPolicy.ShouldRequirePreyMark(
                    hasActivePrey,
                    markLegal,
                    candidateIsControllerMark));
        }

        [Fact]
        public void Controller_PrefersBaseFlairForTheMarkedPreyTool()
        {
            Assert.Equal(
                13749,
                OuginakAdventurerController.SelectAcharnementSpell(new[] { 13805, 13749 }));
        }

        [Fact]
        public void Controller_UsesAlternateMarkedPreyToolWhenBaseIsUnavailable()
        {
            Assert.Equal(
                13805,
                OuginakAdventurerController.SelectAcharnementSpell(new[] { 13805 }));
        }

        [Theory]
        [InlineData((int)EffectsEnum.Effect_CastSpell_1160, 23977, true)]
        [InlineData((int)EffectsEnum.Effect_TriggerBuff, 23977, true)]
        [InlineData((int)EffectsEnum.Effect_CastSpell_1160, 23978, false)]
        [InlineData((int)EffectsEnum.Effect_DamageEarth, 23977, false)]
        public void Controller_RecognizesOnlyTheRageIncrementPayload(
            int effectId,
            int payloadSpellId,
            bool expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerController.IsRageGeneratingEffect(
                    effectId,
                    payloadSpellId));
        }

        [Theory]
        [InlineData(true, false, true, false, true, true)]
        [InlineData(true, false, true, true, true, false)]
        [InlineData(true, true, true, false, true, false)]
        [InlineData(false, false, true, false, true, false)]
        [InlineData(true, false, false, false, true, false)]
        [InlineData(true, false, true, false, false, false)]
        public void Policy_RequiresRageBuilderOnlyWhenThePreyToolCanBeOpened(
            bool targetHasPrey,
            bool hasRage,
            bool hasMarkedPreyTool,
            bool candidateIsRageBuilder,
            bool rageBuilderLegal,
            bool expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerPolicy.ShouldRequireRageBuilder(
                    targetHasPrey,
                    hasRage,
                    hasMarkedPreyTool,
                    candidateIsRageBuilder,
                    rageBuilderLegal));
        }

        [Theory]
        [InlineData(true, true, true, false, true)]
        [InlineData(true, true, true, true, false)]
        [InlineData(true, false, true, false, false)]
        [InlineData(true, true, false, false, false)]
        [InlineData(false, true, true, false, false)]
        public void Policy_MakesMarkedPreyToolAtomicAgainstOtherActions(
            bool targetHasPrey,
            bool hasRage,
            bool toolLegal,
            bool candidateIsTool,
            bool expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerPolicy.ShouldRejectActionBeforeMarkedPreyTool(
                    targetHasPrey,
                    hasRage,
                    toolLegal,
                    candidateIsTool));
        }

        [Fact]
        public void SpecialRules_AllowControllerOwnedMarkedPreyToolProposal()
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = 13749,
                IntentSource = "Ouginak:controller"
            };

            Assert.True(
                SpecialSpellRuleRegistry.Instance.Allows(
                    AdventurerContext.CreateTest(PlayableBreedEnum.Ouginak, AdventurerElement.Earth),
                    candidate));
        }

        [Fact]
        public void SpecialRules_RejectUnprovenMarkedPreyToolCast()
        {
            var candidate = new AdventurerCandidate { SpellId = 13749 };

            Assert.False(
                SpecialSpellRuleRegistry.Instance.Allows(
                    AdventurerContext.CreateTest(PlayableBreedEnum.Ouginak, AdventurerElement.Earth),
                    candidate));
        }

        [Theory]
        [InlineData(15, 25d)]
        [InlineData(25, 35d)]
        [InlineData(0, 10d)]
        public void Controller_MeasuresRealMarkHeal(
            int healingPercent,
            double expected)
        {
            var payoff = OuginakAdventurerController.CalculatePreyPayoff(
                healingPercent,
                missingLife: 50,
                bestDominantDamage: 100);

            Assert.Equal(expected, payoff);
        }

        [Fact]
        public void Controller_DoesNotInventUnlockedDamageForPreyUtilityEffects()
        {
            var payoff = OuginakAdventurerController.CalculatePreyPayoff(
                healingPercent: 0,
                missingLife: 0,
                bestDominantDamage: 100);

            Assert.Equal(10d, payoff);
        }

        [Theory]
        [InlineData(15, 100, 50, 8, 66d)]
        [InlineData(15, 20, 50, 8, 30d)]
        [InlineData(15, 0, 50, 8, 10d)]
        public void Controller_ValuesPermanentPreyHealingAcrossSustainedPressure(
            int healingPercent,
            int missingLife,
            int bestDominantDamage,
            int expectedHitCount,
            double expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerController.CalculatePreyPayoff(
                    healingPercent,
                    missingLife,
                    bestDominantDamage,
                    expectedHitCount));
        }

        [Theory]
        [InlineData(100, 0, 200d)]
        [InlineData(100, 2, 300d)]
        [InlineData(100, 8, 400d)]
        [InlineData(70, 1, 140d)]
        [InlineData(0, 3, 0d)]
        public void Controller_ValuesRageConversionBeforeTheStrike(
            int flatPuissance,
            int boostedHits,
            double expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerController.CalculateRageConversionPayoff(
                    flatPuissance,
                    boostedHits));
        }

        [Theory]
        [InlineData(true, true, true, 10d, true)]
        [InlineData(false, true, true, 10d, false)]
        [InlineData(true, false, true, 10d, false)]
        [InlineData(true, true, false, 10d, false)]
        [InlineData(true, true, true, 0d, false)]
        public void Controller_ApproachesOnlyForSafeNextTurnProgress(
            bool provesProgress,
            bool safe,
            bool opensNextTurn,
            double payoff,
            bool expected)
        {
            Assert.Equal(
                expected,
                OuginakAdventurerController.ShouldProposePreyApproach(
                    provesProgress,
                    safe,
                    opensNextTurn,
                    payoff));
        }
    }
}

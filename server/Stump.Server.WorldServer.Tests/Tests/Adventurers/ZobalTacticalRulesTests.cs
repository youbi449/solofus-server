using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class ZobalTacticalRulesTests
    {
        [Fact]
        public void OpeningPlastronRequiresTheFirstRoundAndAnAdjacentAlly()
        {
            Assert.True(ZobalTacticalRules.ShouldOpenPlastron(1, 1));
            Assert.True(ZobalTacticalRules.ShouldOpenPlastron(0, 1));
            Assert.False(ZobalTacticalRules.ShouldOpenPlastron(1, 0));
            Assert.False(ZobalTacticalRules.ShouldOpenPlastron(2, 1));
        }

        [Fact]
        public void TargetShieldStartsAtHalfHealth()
        {
            Assert.True(ZobalTacticalRules.ShouldUseTargetShield(0.50d));
            Assert.False(ZobalTacticalRules.ShouldUseTargetShield(0.5001d));
        }

        [Fact]
        public void ActiveMaskMaySwitchOnceWhenAnotherMaskUnlocksAnAttack()
        {
            Assert.True(ZobalTacticalRules.ShouldTryAlternateMask(
                hasActiveMask: true,
                hasAlternateAttack: true,
                alreadyChangedMask: false));
            Assert.False(ZobalTacticalRules.ShouldTryAlternateMask(
                hasActiveMask: true,
                hasAlternateAttack: true,
                alreadyChangedMask: true));
            Assert.False(ZobalTacticalRules.ShouldTryAlternateMask(
                hasActiveMask: true,
                hasAlternateAttack: false,
                alreadyChangedMask: false));
        }

        [Fact]
        public void CurrentPivotAndFougueUtilitiesRemainAvailableToAutomaticPlanning()
        {
            Assert.True(ZobalTacticalRules.IsAutomaticUtilityAllowed(13410));
            Assert.True(ZobalTacticalRules.IsAutomaticUtilityAllowed(13402));
            Assert.True(ZobalTacticalRules.IsAutomaticUtilityAllowed(13386));
        }

        [Fact]
        public void GenericSemanticActionCannotAttackBeforeTheMaskController()
        {
            Assert.False(ZobalTacticalRules.ShouldAllowSemanticAction(
                isDirectOffense: true,
                isAutomaticUtilityAllowed: true));
            Assert.True(ZobalTacticalRules.ShouldAllowSemanticAction(
                isDirectOffense: false,
                isAutomaticUtilityAllowed: true));
        }

        [Theory]
        [InlineData(13386, 98)]
        [InlineData(13409, 98)]
        [InlineData(13387, 100)]
        [InlineData(13406, 100)]
        [InlineData(13388, 99)]
        [InlineData(13414, 99)]
        public void Every273MaskVariantIsRecognizedWithItsRuntimeState(int spellId, int stateId)
        {
            Assert.True(ZobalAdventurerPolicy.IsMaskSpell(spellId));
            Assert.Equal(stateId, ZobalAdventurerController.MaskState(spellId));
        }


        [Fact]
        public void CatalepsieStateCriterionRequiresTheIntrepidMaskState()
        {
            Assert.True(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new int[0],
                new int[0],
                "HS=98",
                _ => false));
            Assert.False(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                99,
                new int[0],
                new int[0],
                "HS=98",
                _ => false));
            Assert.False(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                100,
                new int[0],
                new int[0],
                "HS=98",
                _ => false));
        }

        [Fact]
        public void MaskProjectionPreservesUnrelatedStateCriteriaWithoutLeakingTheOldMask()
        {
            Assert.True(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new int[0],
                new int[0],
                "HS=98&HS=42",
                state => state == 42 || state == 99));
            Assert.False(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new int[0],
                new int[0],
                "HS=99",
                state => state == 99));
        }

        [Fact]
        public void LegacyMaskStateListsRemainEnforcedAlongsideModernCriteria()
        {
            Assert.False(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new[] { 99 },
                new int[0],
                null,
                _ => false));
            Assert.False(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new int[0],
                new[] { 98 },
                null,
                _ => false));
            Assert.True(ZobalAdventurerController.IsSpellCompatibleWithMaskState(
                98,
                new[] { 98 },
                new int[0],
                null,
                _ => false));
        }

        [Fact]
        public void ProgressFallbackNeedsResourcesAndNoEarlierAction()
        {
            Assert.True(ZobalTacticalRules.ShouldUseProgressFallback(
                hasActionSucceeded: false,
                hasMovementAwaitingAction: false,
                actionPoints: 11,
                movementPoints: 3,
                alreadyAttempted: false));
            Assert.False(ZobalTacticalRules.ShouldUseProgressFallback(
                hasActionSucceeded: true,
                hasMovementAwaitingAction: false,
                actionPoints: 11,
                movementPoints: 3,
                alreadyAttempted: false));
            Assert.False(ZobalTacticalRules.ShouldUseProgressFallback(
                hasActionSucceeded: false,
                hasMovementAwaitingAction: true,
                actionPoints: 11,
                movementPoints: 3,
                alreadyAttempted: false));
            Assert.False(ZobalTacticalRules.ShouldUseProgressFallback(
                hasActionSucceeded: false,
                hasMovementAwaitingAction: false,
                actionPoints: 0,
                movementPoints: 3,
                alreadyAttempted: false));
            Assert.False(ZobalTacticalRules.ShouldUseProgressFallback(
                hasActionSucceeded: false,
                hasMovementAwaitingAction: false,
                actionPoints: 11,
                movementPoints: 3,
                alreadyAttempted: true));
        }
    }
}

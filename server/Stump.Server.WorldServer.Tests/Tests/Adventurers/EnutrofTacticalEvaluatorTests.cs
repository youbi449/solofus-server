using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class EnutrofTacticalEvaluatorTests
    {
        [Fact]
        public void AirBeforeLevel115WithoutLearnedAirSpell_IsMarkedAsFallbackAndReroute()
        {
            var evaluation = EnutrofTacticalEvaluator.Evaluate(
                new EnutrofTacticalSnapshot
                {
                    Level = 100,
                    DominantElement = AdventurerElement.Air,
                    LearnedSpellIds = new int[0]
                },
                new EnutrofTacticalProposal
                {
                    SpellId = 49,
                    IsDominantElementDamage = false,
                    IsLethal = false
                });

            Assert.True(evaluation.Accepted);
            Assert.False(evaluation.HasDominantDamageRoute);
            Assert.True(evaluation.RequiresElementReroute);
            Assert.True(evaluation.IsElementFallback);
            Assert.True(evaluation.AllowOffElementFallback);
        }

        [Fact]
        public void AirAtLevel150WithLearnedAirSpell_AcceptsAirAndRejectsNonLethalFireFallback()
        {
            var snapshot = new EnutrofTacticalSnapshot
            {
                Level = 150,
                DominantElement = AdventurerElement.Air,
                LearnedSpellIds = new[] { 13366 }
            };

            var air = EnutrofTacticalEvaluator.Evaluate(
                snapshot,
                new EnutrofTacticalProposal
                {
                    SpellId = 13366,
                    IsDominantElementDamage = true
                });
            var fireFallback = EnutrofTacticalEvaluator.Evaluate(
                snapshot,
                new EnutrofTacticalProposal
                {
                    SpellId = 49,
                    IsDominantElementDamage = false,
                    IsLethal = false
                });

            Assert.True(air.Accepted);
            Assert.True(air.HasDominantDamageRoute);
            Assert.False(air.IsElementFallback);
            Assert.False(fireFallback.Accepted);
            Assert.Equal("enutrof non-lethal off-element damage rejected", fireFallback.Reason);
        }

        [Fact]
        public void AirAtLevel200WithCompleteLearnedRoute_AcceptsAirAndRejectsNonLethalFallback()
        {
            var snapshot = new EnutrofTacticalSnapshot
            {
                Level = 200,
                DominantElement = AdventurerElement.Air,
                LearnedSpellIds = new[] { 13353, 13366, 13365, 13372 }
            };

            var air = EnutrofTacticalEvaluator.Evaluate(
                snapshot,
                new EnutrofTacticalProposal
                {
                    SpellId = 13372,
                    IsDominantElementDamage = true
                });
            var waterFallback = EnutrofTacticalEvaluator.Evaluate(
                snapshot,
                new EnutrofTacticalProposal
                {
                    SpellId = 51,
                    IsDominantElementDamage = false,
                    IsLethal = false
                });
            var lethalWaterFallback = EnutrofTacticalEvaluator.Evaluate(
                snapshot,
                new EnutrofTacticalProposal
                {
                    SpellId = 51,
                    IsDominantElementDamage = false,
                    IsLethal = true
                });

            Assert.True(air.Accepted);
            Assert.True(air.HasDominantDamageRoute);
            Assert.False(waterFallback.Accepted);
            Assert.True(lethalWaterFallback.Accepted);
            Assert.True(lethalWaterFallback.IsElementFallback);
            Assert.True(lethalWaterFallback.AllowOffElementFallback);
        }

        [Fact]
        public void StateSpell_WithLearnedWithdrawal_UsesSetupComboBonus()
        {
            Assert.Equal(
                EnutrofTacticalEvaluator.StateSetupComboBonus,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    13353,
                    new[] { 13353, 13365 },
                    new int[0]));
            Assert.Equal(
                0d,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    13353,
                    new[] { 13353 },
                    new int[0]));
            Assert.Equal(
                0d,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    13353,
                    new[] { 13353, 13365 },
                    new[] { EnutrofTacticalEvaluator.MonnaieSonnanteState }));
        }

        [Theory]
        [InlineData(13365, 5495)]
        [InlineData(13330, 5493)]
        [InlineData(13335, 5493)]
        [InlineData(13343, 5494)]
        [InlineData(13345, 5494)]
        public void WithdrawalSpell_OnMarkedTarget_UsesPayoffComboBonus(
            int spellId,
            int stateId)
        {
            Assert.Equal(
                EnutrofTacticalEvaluator.WithdrawalComboBonus,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    spellId,
                    new int[0],
                    new[] { stateId }));
            Assert.Equal(
                0d,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    spellId,
                    new int[0],
                    new int[0]));
        }

        [Theory]
        [InlineData(13352, 13330, 5493)]
        [InlineData(13363, 13343, 5494)]
        public void ElementStateSpell_ChainsItsOwnWithdrawalFamily(
            int stateSpellId,
            int withdrawalSpellId,
            int stateId)
        {
            Assert.Equal(
                EnutrofTacticalEvaluator.StateSetupComboBonus,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    stateSpellId,
                    new[] { stateSpellId, withdrawalSpellId },
                    new int[0]));
            Assert.Equal(
                EnutrofTacticalEvaluator.WithdrawalComboBonus,
                EnutrofTacticalEvaluator.EvaluateWithdrawalStateCombo(
                    withdrawalSpellId,
                    new[] { stateSpellId, withdrawalSpellId },
                    new[] { stateId }));
        }
    }
}

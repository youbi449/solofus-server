using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Contracts.Understanding;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class SpellUnderstandingBuilderTests
    {
        [Fact]
        public void ShieldOutcomeIsUnderstoodAsBuff()
        {
            var registry = new SpellContractRegistry();
            var spell = new SpellMechanicalContract
            {
                SpellId = 1,
                SpellName = "Shield test"
            };
            var level = new SpellLevelMechanicalContract
            {
                SpellId = 1,
                SpellLevel = 1,
                Fingerprint = "shield-test"
            };
            var effect = new SpellEffectContract
            {
                RawEffectId = 1020,
                EffectEnumName = "Effect_AddShieldLevelPercent"
            };
            effect.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Shield });
            level.NormalEffects.Add(effect);
            spell.Levels.Add(level);
            registry.Add(spell);

            var understanding = new SpellUnderstandingBuilder(registry).BuildSpell(1);

            Assert.Equal(EffectIntentKind.Buff, understanding.Levels[0].Effects[0].PrimaryIntent);
        }
    }
}

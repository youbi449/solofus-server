using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public class DamageElementTests
    {
        [Fact]
        public void DamageCreatedFromEffectKeepsItsElement()
        {
            var effect = new EffectDice(EffectsEnum.Effect_DamageFireRemainingMP, 0, 20, 30)
            {
                EffectElement = 2
            };

            var damage = new Damage(effect);

            Assert.Equal(2, damage.ElementId);
        }
    }
}

using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class EffectSerializationTests
    {
        [Fact]
        public void Serialize_HiddenStringEffectWithoutTargetMask_DoesNotThrow()
        {
            var effect = new EffectString(EffectsEnum.Effect_Seek, "BountyArea:1")
            {
                Hidden = true
            };

            var serialized = EffectManager.Instance.SerializeEffects(new EffectBase[] { effect });

            Assert.NotEmpty(serialized);
        }

        [Fact]
        public void Serialize_FullEffectWithoutTriggers_DoesNotThrow()
        {
            var effect = new EffectBase((short)EffectsEnum.Effect_Seek, new EffectBase())
            {
                Hidden = true,
                TargetMask = "a"
            };

            var serialized = EffectManager.Instance.SerializeEffects(new[] { effect });

            Assert.NotEmpty(serialized);
        }
    }
}

using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ClientOnlyEffectRulesTests
    {
        static EffectDice ClientOnly(EffectsEnum id, int value, int diceNum, int diceFace)
        {
            return new EffectDice(id, value, diceNum, diceFace) { ForClientOnly = true };
        }

        [Fact]
        public void InvocationTooltips_AreSkipped_ButConsumeStripIsKept()
        {
            var effects = new List<EffectDice>();

            Assert.True(ClientOnlyEffectRules.ShouldSkip(
                13998, 2, ClientOnly(EffectsEnum.Effect_Summon, 0, 5789, 1), effects));
            Assert.False(ClientOnlyEffectRules.ShouldSkip(
                13998, 2, ClientOnly(EffectsEnum.Effect_2794, 0, 14179, 1), effects));
        }

        [Fact]
        public void ClientOnlySummon_IsSkippedWhenTheLevelHasAServerEffect()
        {
            var effects = new List<EffectDice>
            {
                new EffectDice(EffectsEnum.Effect_AddState, 0, 0, 0)
            };

            Assert.True(ClientOnlyEffectRules.ShouldSkip(
                12979, 1, ClientOnly(EffectsEnum.Effect_Summon, 0, 7864, 1), effects));
        }

        [Fact]
        public void ClientOnlySummon_IsKeptWhenItIsTheOnlyDriver()
        {
            var effects = new List<EffectDice>
            {
                ClientOnly(EffectsEnum.Effect_Summon, 0, 7139, 1)
            };

            Assert.False(ClientOnlyEffectRules.ShouldSkip(24627, 20, effects[0], effects));
        }

        [Fact]
        public void ClientPreviewTwin_IsSkipped()
        {
            var server = new EffectDice(EffectsEnum.Effect_DamageWater, 0, 11, 13);
            var preview = ClientOnly(EffectsEnum.Effect_DamageWater, 0, 11, 13);
            var effects = new List<EffectDice> { server, preview };

            Assert.True(ClientOnlyEffectRules.ShouldSkip(25875, 7, preview, effects));
            Assert.False(ClientOnlyEffectRules.ShouldSkip(25875, 7, server, effects));
        }

        [Fact]
        public void ClientPreviewWithDifferentDisplayDice_IsSkippedOnSameExecutionSurface()
        {
            var server = new EffectDice(EffectsEnum.Effect_DamageFire, 0, 11, 14)
            {
                TargetMask = "a,A",
                ZoneShape = SpellShapeEnum.P,
                ZoneSize = 1,
                Triggers = "I"
            };
            var preview = ClientOnly(EffectsEnum.Effect_DamageFire, 0, 14, 0);
            preview.TargetMask = "a,A";
            preview.ZoneShape = SpellShapeEnum.P;
            preview.ZoneSize = 1;
            preview.Triggers = "I";
            var effects = new List<EffectDice> { server, preview };

            Assert.True(ClientOnlyEffectRules.ShouldSkip(13244, 5, preview, effects));
            Assert.False(ClientOnlyEffectRules.ShouldSkip(13244, 5, server, effects));
        }

        [Fact]
        public void ClientOnlyEffectWithDifferentExecutionSurface_IsKept()
        {
            var server = new EffectDice(EffectsEnum.Effect_DamageFire, 0, 11, 14)
            {
                TargetMask = "A",
                ZoneShape = SpellShapeEnum.P,
                ZoneSize = 1,
                Triggers = "I"
            };
            var clientOnly = ClientOnly(EffectsEnum.Effect_DamageFire, 0, 14, 0);
            clientOnly.TargetMask = "A";
            clientOnly.ZoneShape = SpellShapeEnum.C;
            clientOnly.ZoneSize = 2;
            clientOnly.Triggers = "I";
            var effects = new List<EffectDice> { server, clientOnly };

            Assert.False(ClientOnlyEffectRules.ShouldSkip(13244, 5, clientOnly, effects));
        }

        [Fact]
        public void DifferentClientOnlyState_OnSameSurface_IsKept()
        {
            var server = new EffectDice(EffectsEnum.Effect_AddState, 100, 0, 0)
            {
                TargetMask = "A",
                ZoneShape = SpellShapeEnum.P,
                ZoneSize = 1,
                Triggers = "I"
            };
            var clientOnly = ClientOnly(EffectsEnum.Effect_AddState, 200, 0, 0);
            clientOnly.TargetMask = "A";
            clientOnly.ZoneShape = SpellShapeEnum.P;
            clientOnly.ZoneSize = 1;
            clientOnly.Triggers = "I";
            var effects = new List<EffectDice> { server, clientOnly };

            Assert.False(ClientOnlyEffectRules.ShouldSkip(99999, 5, clientOnly, effects));
        }

        [Fact]
        public void ServerEffects_AreNeverSkipped()
        {
            var effect = new EffectDice(EffectsEnum.Effect_Summon, 0, 5789, 1);

            Assert.False(ClientOnlyEffectRules.ShouldSkip(
                13998, 2, effect, new List<EffectDice> { effect }));
        }

        [Fact]
        public void NativeChargeDriver_Effect1019_IsHandledByCastSpell()
        {
            var rules = ReadWorldServerFile("game", "effects", "ClientOnlyEffectRules.cs");
            Assert.Contains("Effect_1019", rules);

            var castSpell = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Others", "CastSpell.cs");
            Assert.Contains("[EffectHandler(EffectsEnum.Effect_1019)]", castSpell);
            Assert.Contains("Effect.EffectId == EffectsEnum.Effect_1019", castSpell);
            Assert.Contains("Caster.CastAutoSpell(spell, Caster.Cell)", castSpell);
        }

        static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                System.Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = System.IO.Path.Combine(directory.FullName, System.IO.Path.Combine(pathParts));
                if (System.IO.File.Exists(path))
                    return System.IO.File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new System.IO.FileNotFoundException(System.IO.Path.Combine(parts));
        }
    }
}

using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class DamageInterceptOwnershipRegressionTests
    {
        [Fact]
        public void EgideStaticShieldOwnsItsSanctuaryDamageIntercept()
        {
            var source = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Damage", "DamageIntercept.cs");

            Assert.Contains("Spell.Id == EgideAuraSpellId", source);
            Assert.Contains("MarkTrigger.CastedSpell.Id == EgideSpellId", source);
            Assert.Contains("Fight.GetOneFighter(MarkTrigger.CenterCell) as SummonedMonster", source);
            Assert.Contains("shield.SummoningEffect.Spell.Id == EgideSpellId", source);
        }

        [Fact]
        public void SoulBreakerUsesTheTargetedTurretAsDamageInterceptor()
        {
            var source = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Damage", "DamageIntercept.cs");

            Assert.Contains("Spell.Id == SoulBreakerSpellId", source);
            Assert.Contains("Fight.GetOneFighter(TargetedCell) as SummonedTurret", source);
            Assert.Contains("m_interceptorOverrides[buff] = interceptorOverride", source);
        }

        [Fact]
        public void LivingBagUsesTheSummonedBagAsDamageInterceptor()
        {
            var source = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Damage", "DamageIntercept.cs");

            Assert.Contains("Spell.Id == LivingBagSpellId", source);
            Assert.Contains("Fight.GetOneFighter(TargetedCell) as SummonedMonster", source);
            Assert.Contains("bag.Monster.Template.Id == LivingBagMonsterId", source);
            Assert.Contains("bag.SummoningEffect.Spell.Id == LivingBagSpellId", source);
        }

        [Fact]
        public void SacrificeKeepsTheHistoricalCasterOwnership()
        {
            var source = ReadWorldServerFile(
                "game", "effects", "handlers", "Spells", "Damage", "DamageIntercept.cs");

            Assert.Contains("interceptor = Caster;", source);
            Assert.DoesNotContain("12739", source);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}

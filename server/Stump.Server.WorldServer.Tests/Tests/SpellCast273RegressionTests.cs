using System.IO;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Armor;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class SpellCast273RegressionTests
    {
        [Fact]
        public void EffectiveSpellApCostIncludesSpellCostIncrease()
        {
            Assert.Equal(3, FightActor.ComputeEffectiveSpellApCost(2, 0, 1));
            Assert.Equal(4, FightActor.ComputeEffectiveSpellApCost(4, 1, 1));
            Assert.Equal(2, FightActor.ComputeEffectiveSpellApCost(3, 1, 0));
        }

        [Fact]
        public void RemovingTemporaryApCannotExposeNegativeAvailableAp()
        {
            var ap = new StatsAP(null, 12)
            {
                Context = 1,
                Used = 13
            };

            Assert.Equal(0, ap.Total);

            ap.Context = 0;

            Assert.Equal(12, ap.TotalMax);
            Assert.Equal(0, ap.Total);
        }

        [Fact]
        public void EffectBasePriorityDoesNotReadANullTemplate()
        {
            var source = File.ReadAllText(Path.Combine(
                FindRepoRoot(),
                "server",
                "stump.server.worldserver",
                "game",
                "effects",
                "Instances",
                "EffectBase.cs"));
            Assert.Contains("var template = Template;", source);
            Assert.Contains("template != null ? template.EffectPriority : 0", source);
            Assert.DoesNotContain("m_priority == 0 ? Template.EffectPriority", source);
        }

        [Fact]
        public void CastSpellSkipsMissingSubspellTemplates()
        {
            var source = File.ReadAllText(Path.Combine(
                FindRepoRoot(),
                "server",
                "stump.server.worldserver",
                "game",
                "effects",
                "handlers",
                "Spells",
                "Others",
                "CastSpell.cs"));
            Assert.Contains("GetSpellTemplate(subSpellId) == null", source);
            Assert.Contains("return false;", source);
        }

        [Fact]
        public void SummonedMonsterLevelUsesTheSummonerLevel()
        {
            var source = File.ReadAllText(Path.Combine(
                FindRepoRoot(),
                "server",
                "stump.server.worldserver",
                "game",
                "actors",
                "Fight",
                "SummonedMonster.cs"));
            Assert.Contains("Summoner != null ? Summoner.Level", source);
            Assert.DoesNotContain("get { return (byte)Monster.Level; }", source);
        }

        [Fact]
        public void GiveShieldLevelPercentUsesSummonerLevelWhenTheCasterIsSummoned()
        {
            Assert.Equal(1, GiveShieldLevelPercent.ComputeShieldAmount(1, 0, 100));
            Assert.Equal(27, GiveShieldLevelPercent.ComputeShieldAmount(1, 27, 100));
            Assert.Equal(200, GiveShieldLevelPercent.ComputeShieldAmount(1, 250, 100));

            var source = File.ReadAllText(Path.Combine(
                FindRepoRoot(),
                "server",
                "stump.server.worldserver",
                "game",
                "effects",
                "handlers",
                "Spells",
                "Armor",
                "GiveShieldLevelPercent.cs"));
            Assert.Contains("ComputeShieldAmount(Caster.Level, summonerLevel, integerEffect.Value)", source);
            Assert.Contains("Caster.Summoner != null ? Caster.Summoner.Level", source);
        }

        [Fact]
        public void TeleportWithMonsterMaskDoesNotMoveTheCasterByDefault()
        {
            var source = File.ReadAllText(Path.Combine(
                FindRepoRoot(),
                "server",
                "stump.server.worldserver",
                "game",
                "effects",
                "handlers",
                "Spells",
                "Move",
                "Teleportation.cs"));
            Assert.Contains("Targets.OfType<MonsterCriterion>()", source);
            Assert.Contains("if (actors.Length == 0)", source);
            Assert.Contains("return false;", source);
        }

        static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "solofus.sln"))
                    || File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
                    return dir.FullName;
                dir = dir.Parent;
            }

            return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "..", ".."));
        }
    }
}

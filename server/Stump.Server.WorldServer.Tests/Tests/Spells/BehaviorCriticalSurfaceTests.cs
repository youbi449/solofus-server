using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Contracts.Tactics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class BehaviorCriticalSurfaceTests
    {
        [Fact]
        [Trait("Category", "BehaviorCriticalSurface")]
        public void Collector_BuildsRiskTiersAndIncludesOsamodasOverlays()
        {
            var registry = BuildSyntheticRegistry();
            var report = new BehaviorCriticalSurfaceCollector().Build(
                registry,
                AdventurerTacticalOverlayManifest.CreateDefault());

            Assert.Equal("pass", report.Status);
            Assert.Equal("BlockingBehaviorCriticalSurface", report.Mode);
            Assert.True(report.InventoryFingerprintCount > 0);
            Assert.True(report.P0Count > 0);
            Assert.True(report.P1Count > 0);
            Assert.True(report.P2Count > 0);
            Assert.True(report.CriticalEntryCount == report.P0Count + report.P1Count);

            var motivationalSting = report.Entries.Single(entry => entry.SpellId == 12554);
            Assert.Equal("P0", motivationalSting.RiskTier);
            Assert.Contains("tactical-overlay", motivationalSting.DiscoverySources);

            var primeSummon = report.Entries.Single(entry => entry.SpellId == 13998);
            Assert.Equal("P0", primeSummon.RiskTier);
            Assert.Contains("tactical-overlay", primeSummon.DiscoverySources);
        }

        [Fact]
        [Trait("Category", "BehaviorCriticalSurface")]
        public void DefaultOsamodasOverlays_UseCurrent273SpellIds()
        {
            var manifest = AdventurerTacticalOverlayManifest.CreateDefault();

            Assert.Equal(2, manifest.Version);
            Assert.Equal(
                new[] { 12554, 13998, 14006, 14007, 14008, 14009, 14010 },
                manifest.Entries.Select(entry => entry.SpellId).ToArray());
        }

        [Fact]
        [Trait("Category", "BehaviorCriticalSurface")]
        public void Export_WritesSurfaceAndUnknownActualCastsBacklog()
        {
            var outputDirectory = Path.Combine(Path.GetTempPath(), "solofus-behavior-surface-tests");
            var surfacePath = Path.Combine(outputDirectory, "behavior-critical-surface.json");
            var unknownPath = Path.Combine(outputDirectory, "unknown-actual-casts.json");

            var result = new BehaviorCriticalSurfaceCollector().Export(surfacePath, unknownPath);

            Assert.Equal("pass", result.Status);
            Assert.True(File.Exists(surfacePath), surfacePath);
            Assert.True(File.Exists(unknownPath), unknownPath);
            Assert.Equal(0, result.UnknownActualCasts.UnknownActualCastCount);
            Assert.Contains("\"Mode\": \"BlockingBehaviorCriticalSurface\"", File.ReadAllText(surfacePath));
            Assert.Contains("\"UnknownActualCastCount\": 0", File.ReadAllText(unknownPath));
        }

        private static SpellContractRegistry BuildSyntheticRegistry()
        {
            var registry = new SpellContractRegistry();
            registry.Add(BuildSpell(12554, "Piqûre Motivante", "fp-osamodas-sting"));
            registry.Add(BuildSpell(13998, "Prime", "fp-osamodas-prime"));
            registry.Add(BuildSpell(1000, "Direct hit", "fp-direct-hit", OutcomeContractKind.Damage));
            registry.Add(BuildSpell(1001, "Inventory only", "fp-inventory-only"));
            return registry;
        }

        private static SpellMechanicalContract BuildSpell(
            int spellId,
            string spellName,
            string fingerprint,
            params OutcomeContractKind[] outcomes)
        {
            var spell = new SpellMechanicalContract
            {
                SpellId = spellId,
                SpellName = spellName
            };
            var level = new SpellLevelMechanicalContract
            {
                SpellId = spellId,
                SpellName = spellName,
                SpellLevel = 1,
                Breed = PlayableBreedEnum.Osamodas,
                Source = "synthetic-test",
                Fingerprint = fingerprint
            };
            if (outcomes.Length > 0)
            {
                var effect = new SpellEffectContract { RawEffectId = 1 };
                foreach (var outcome in outcomes)
                    effect.ExpectedOutcomes.Add(new OutcomeContract { Kind = outcome });
                level.NormalEffects.Add(effect);
            }

            spell.Levels.Add(level);
            return spell;
        }
    }
}

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Contracts.RotationCoverage;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Spells
{
    public sealed class RotationCoverageExportPathTests
    {
        private static readonly string[] Breeds =
        {
            "Feca", "Osamodas", "Enutrof", "Sram", "Xelor", "Ecaflip", "Eniripsa", "Iop", "Cra",
            "Sadida", "Sacrieur", "Pandawa", "Roublard", "Zobal", "Steamer", "Eliotrope", "Huppermage",
            "Ouginak", "Forgelance"
        };

        private static readonly string[] Elements = { "Fire", "Water", "Earth", "Air" };

        [Fact]
        public void ResolveRotationCoverageRuntimeDirectory_UsesWorldConsoleWorkflowDirectory()
        {
            var expected = Path.GetFullPath(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                ".workflow",
                "combat-runtime"));

            Assert.Equal(expected, AdventurerSpellContractCli.ResolveRotationCoverageRuntimeDirectory());
        }

        [Fact]
        public void RuntimeRotationCoverage_RequiresAll19BreedsFourElementsAndBothVariantProfiles()
        {
            var root = Path.Combine(Path.GetTempPath(), "runtime-rotation-coverage-" + Guid.NewGuid().ToString("N"));
            var hash = "0123456789abcdef";
            Directory.CreateDirectory(root);

            try
            {
                var inventory = BuildInventory();
                WriteCompleteMatrix(root, hash);

                var pass = new RuntimeRotationCoverage().Build(root, hash, inventory);

                Assert.Equal("pass", pass.Status);
                Assert.Equal(19, pass.BreedCount);
                Assert.Equal(76, pass.BreedElementCount);
                Assert.Equal(152, pass.RouteProfileCount);
                Assert.Equal(76, pass.BaseRouteProfileCount);
                Assert.Equal(76, pass.AlternateRouteProfileCount);
                Assert.Equal(0, pass.MissingBehaviorCount);
                Assert.Equal(0, pass.UnknownSpellCount);
                Assert.Equal(0, pass.BlockingIssueCount);
                Assert.Equal(152, pass.EntryCount);
                Assert.Equal(152, pass.ObservedUsefulCount);

                File.Delete(Path.Combine(root, "Forgelance-alternate.json"));
                var fail = new RuntimeRotationCoverage().Build(root, hash, inventory);

                Assert.Equal("fail", fail.Status);
                Assert.Equal(148, fail.RouteProfileCount);
                Assert.Equal(4, fail.MissingRouteProfiles.Count);
                Assert.Contains(fail.MissingRouteProfiles, value => value == "Forgelance/Fire/alternate");
                Assert.True(fail.BlockingIssueCount > 0);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [Fact]
        public void RuntimeRotationCoverage_DoesNotCreditEvidenceFromAnotherVariantProfile()
        {
            var root = Path.Combine(Path.GetTempPath(), "runtime-rotation-profile-scope-" + Guid.NewGuid().ToString("N"));
            var hash = "0123456789abcdef";
            Directory.CreateDirectory(root);

            try
            {
                var inventory = BuildInventory();
                WriteCompleteMatrix(root, hash);
                var alternatePath = Path.Combine(root, "Feca-alternate.json");
                var alternate = JObject.Parse(File.ReadAllText(alternatePath));
                foreach (var run in (JArray)alternate["Runs"])
                    ((JObject)run)["Actions"] = new JArray();
                File.WriteAllText(alternatePath, alternate.ToString(Formatting.Indented));

                var report = new RuntimeRotationCoverage().Build(root, hash, inventory);

                Assert.Equal("fail", report.Status);
                Assert.Equal(4, report.MissingBehaviorCount);
                Assert.All(
                    report.Entries.Where(entry => entry.Breed == "Feca" && entry.VariantProfile == "alternate"),
                    entry => Assert.Equal(RotationCoverageStatus.NeedsScenario, entry.Status));
                Assert.All(
                    report.Entries.Where(entry => entry.Breed == "Feca" && entry.VariantProfile == "base"),
                    entry => Assert.Equal(RotationCoverageStatus.ObservedUseful, entry.Status));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        private static AdventurerSpellInventoryReport BuildInventory()
        {
            var inventory = new AdventurerSpellInventoryReport();
            for (var index = 0; index < Breeds.Length; index++)
            {
                var breed = Breeds[index];
                inventory.Breeds.Add(new AdventurerBreedSpellInventory
                {
                    BreedId = index + 1,
                    BreedName = breed
                });
                var spell = new AdventurerSpellInventoryEntry
                {
                    SpellId = 20000 + index,
                    SpellName = breed + " Test Route"
                };
                spell.Coverage.Add(new AdventurerSpellCoverage
                {
                    BreedId = index + 1,
                    BreedName = breed,
                    Source = "breed"
                });
                inventory.Spells.Add(spell);
            }
            return inventory;
        }

        private static void WriteCompleteMatrix(string root, string hash)
        {
            for (var index = 0; index < Breeds.Length; index++)
            {
                var breed = Breeds[index];
                var spellId = 20000 + index;
                WriteMatrixReport(root, hash, breed, spellId, "base");
                WriteMatrixReport(root, hash, breed, spellId, "alternate");
            }
        }

        private static void WriteMatrixReport(
            string root,
            string hash,
            string breed,
            int spellId,
            string profile)
        {
            var options = new JObject
            {
                ["BreedName"] = breed,
                ["AllElements"] = true,
                ["VariantProfile"] = profile
            };
            if (profile == "alternate")
            {
                options["OpponentBreedName"] = "Iop";
                options["OpponentElementName"] = "Earth";
                options["OpponentLevel"] = 200;
            }

            var runs = new JArray();
            foreach (var element in Elements)
            {
                runs.Add(new JObject
                {
                    ["Verdict"] = "pass",
                    ["ProofClass"] = "FULL",
                    ["TeamVerdict"] = "FULL",
                    ["WorldServerDllHash"] = hash,
                    ["TechnicalError"] = false,
                    ["SerializationErrors"] = 0,
                    ["Violations"] = new JArray(),
                    ["SpellCoverageActors"] = new JArray(new JObject
                    {
                        ["ActorId"] = -1d,
                        ["Allied"] = true,
                        ["Breed"] = breed,
                        ["Element"] = element,
                        ["Level"] = 200,
                        ["LearnedSpells"] = new JArray(new JObject
                        {
                            ["SpellId"] = spellId,
                            ["SpellLevel"] = 1,
                            ["Name"] = breed + " Test Route"
                        }),
                        ["DominantElementSpellIds"] = new JArray(spellId)
                    }),
                    ["Actions"] = new JArray(new JObject
                    {
                        ["Kind"] = "spell",
                        ["ActorId"] = -1d,
                        ["SpellId"] = spellId,
                        ["Outcome"] = "useful",
                        ["HasObservedUsefulEffect"] = true
                    }),
                    ["Turns"] = new JArray()
                });
            }

            var report = new JObject
            {
                ["Verdict"] = "pass",
                ["Options"] = options,
                ["Runs"] = runs,
                ["Violations"] = new JArray()
            };
            File.WriteAllText(
                Path.Combine(root, breed + "-" + profile + ".json"),
                report.ToString(Formatting.Indented));
        }
    }
}

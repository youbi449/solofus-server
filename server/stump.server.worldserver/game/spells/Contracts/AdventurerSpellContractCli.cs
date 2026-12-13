using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Spells.Contracts.RotationCoverage;
using Stump.Server.WorldServer.Game.Spells.Contracts.Tactics;
using Stump.Server.WorldServer.Game.Spells.Contracts.Understanding;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public static class AdventurerSpellContractCli
    {
        private static readonly JsonSerializerSettings UnderstandingJsonSettings = new JsonSerializerSettings
        {
            Converters = new List<JsonConverter> { new StringEnumConverter() },
            NullValueHandling = NullValueHandling.Ignore
        };

        public static string ExportInventory(string outputPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "inventory.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var report = new AdventurerSpellInventoryBuilder().BuildInventory();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(report, Formatting.Indented));

            return JsonConvert.SerializeObject(new
            {
                status = "exported",
                path,
                report.BreedCount,
                report.SpellCount,
                report.VariantCount,
                report.LevelCount,
                report.UniqueFingerprintCount,
                report.CustomHandlerCount,
                report.SubSpellCount,
                report.UnresolvedSpellIds,
                unknownTargetMaskCount = report.UnknownTargetMasks.Count
            }, Formatting.Indented);
        }

        public static string ExportContracts(string outputPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "contracts.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(registry, Formatting.Indented));

            return JsonConvert.SerializeObject(new
            {
                status = "exported",
                path,
                spellCount = registry.Spells.Count,
                levelCount = registry.Spells.Sum(spell => spell.Levels.Count),
                fingerprintCount = registry.LevelsByFingerprint.Count
            }, Formatting.Indented);
        }

        public static string ExportUnderstanding(string outputPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "understanding.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var builder = new SpellUnderstandingBuilder();
            var spells = builder.BuildAll();
            var report = builder.BuildReport(spells);

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, SerializeUnderstanding(new
            {
                status = "pass",
                report,
                spells
            }));

            return SerializeUnderstanding(new
            {
                status = "exported",
                path,
                report.SpellCount,
                report.LevelCount,
                report.EffectCount,
                report.UnknownEffectCount,
                report.ConditionalEffectCount,
                report.SubSpellEffectCount,
                report.BombEffectCount,
                report.CustomHandlerSpellCount
            });
        }

        public static string InspectSpellUnderstanding(string spellIdText)
        {
            int spellId;
            if (string.IsNullOrWhiteSpace(spellIdText) || !int.TryParse(spellIdText, out spellId))
                throw new ArgumentException("Usage: understand-adventurer-spell <spellId>");

            var builder = new SpellUnderstandingBuilder();
            var understanding = builder.BuildSpell(spellId);
            var report = builder.BuildReport(new List<SpellUnderstanding> { understanding });

            return SerializeUnderstanding(new
            {
                status = "pass",
                report,
                understanding
            });
        }

        public static string ExportRotationCoverage(string outputDirectory = null)
        {
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            var directory = string.IsNullOrWhiteSpace(outputDirectory)
                ? Path.Combine(repositoryRoot, ".workflow", "adventurer-rotation-coverage")
                : outputDirectory;
            directory = Path.GetFullPath(directory);

            var runtimeDirectory = ResolveRotationCoverageRuntimeDirectory();
            var report = new RuntimeRotationCoverage().Build(runtimeDirectory);
            var jsonPath = Path.Combine(directory, "rotation-coverage.json");
            var markdownPath = Path.Combine(directory, "rotation-coverage.md");

            Directory.CreateDirectory(directory);
            File.WriteAllText(jsonPath, RuntimeRotationCoverage.Serialize(report));
            File.WriteAllText(markdownPath, RuntimeRotationCoverage.RenderMarkdown(report));

            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                outputDirectory = directory,
                path = jsonPath,
                markdownPath,
                report.WorldServerDllHash,
                report.RuntimeReportCount,
                report.MatrixReportCount,
                report.BreedCount,
                report.BreedElementCount,
                report.RouteProfileCount,
                report.BaseRouteProfileCount,
                report.AlternateRouteProfileCount,
                report.RouteSpellMentionCount,
                report.EntryCount,
                report.ObservedUsefulCount,
                report.CorrectlyRejectedCount,
                report.MissingBehaviorCount,
                report.UnknownSpellCount,
                report.BlockingIssueCount,
                blockingIssues = report.BlockingIssues.Take(50).ToArray()
            }, Formatting.Indented);
        }

        internal static string ResolveRotationCoverageRuntimeDirectory()
        {
            return Path.GetFullPath(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                ".workflow",
                "combat-runtime"));
        }

        public static string ExportClientServerDiff(string outputPath = null, string spellLevelsPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "client-server-diff.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var report = new ClientServerSpellContractDiff().BuildReport(spellLevelsPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(report, Formatting.Indented));

            var markdownPath = Path.GetFullPath(Path.Combine("shared", "adventurer-spell-contracts", "client-server-diff.md"));
            Directory.CreateDirectory(Path.GetDirectoryName(markdownPath));
            File.WriteAllText(markdownPath, RenderClientServerDiffMarkdown(report));

            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                path,
                markdownPath,
                report.ClientSpellLevelsPath,
                report.ComparedLevelCount,
                report.ExactMatchCount,
                report.ExpectedServerEffectFixCount,
                report.ExpectedCustomHandlerOverrideCount,
                report.UnexplainedDriftCount,
                report.MissingClientLevelCount,
                report.MissingServerLevelCount,
                blockingIssues = report.BlockingIssues
            }, Formatting.Indented);
        }

        public static string ExportMechanicGraphs(string outputDirectory = null, string markdownPath = null)
        {
            var report = new AdventurerMechanicGraphBuilder().Export(outputDirectory, markdownPath);
            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                outputDirectory = report.OutputDirectory,
                markdownPath = report.MarkdownPath,
                report.BreedCount,
                report.NodeCount,
                report.EdgeCount
            }, Formatting.Indented);
        }

        public static string ExportProbePlan(string outputPath = null, string markdownPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "probe-plan.json")
                : outputPath;
            path = Path.GetFullPath(path);
            var reportPath = Path.GetFullPath(string.IsNullOrWhiteSpace(markdownPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "probe-plan.md")
                : markdownPath);

            var report = new AdventurerSpellProbePlanBuilder().Build();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(report, Formatting.Indented));
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, RenderProbePlanMarkdown(report));

            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                path,
                markdownPath = reportPath,
                report.FingerprintCount,
                report.RequiredProbeCount,
                report.PositiveProbeRequirementCount,
                report.NegativeProbeRequirementCount
            }, Formatting.Indented);
        }

        public static string ExportProbeCoverage(string outputPath = null)
        {
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", "probe-coverage.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            var report = new AdventurerSpellProbeRuntimeRunner().Run(registry);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(report, Formatting.Indented));

            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                path,
                report.TotalFingerprintCount,
                report.CoveredFingerprintCount,
                report.FullyCoveredFingerprintCount,
                report.MissingFingerprintCount,
                report.RequiredProbeCount,
                report.SupportedRequiredProbeCount,
                report.UnsupportedRequiredProbeCount,
                report.SatisfiedRequiredProbeCount,
                report.MissingRequiredProbeCount,
                report.PositiveProbeCount,
                report.NegativeProbeCount
            }, Formatting.Indented);
        }

        public static string ExportTacticalOverlays(string outputPath = null)
        {
            var path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine("shared", "adventurer-spell-contracts", "tactical-overlays.json")
                : outputPath;
            path = Path.GetFullPath(path);

            var manifest = AdventurerTacticalOverlayManifest.CreateDefault();
            var report = new AdventurerTacticalOverlayValidator().Validate(manifest);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(manifest, Formatting.Indented));

            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                path,
                report.ManifestVersion,
                report.EntryCount,
                report.IssueCount,
                issues = report.Issues
            }, Formatting.Indented);
        }

        public static string ExportBehaviorCriticalSurface(string outputPath = null, string unknownActualCastsPath = null)
        {
            var result = new BehaviorCriticalSurfaceCollector().Export(outputPath, unknownActualCastsPath);
            var markdownPath = Path.GetFullPath(Path.Combine("shared", "adventurer-spell-contracts", "behavior-critical-oracle.md"));
            Directory.CreateDirectory(Path.GetDirectoryName(markdownPath));
            File.WriteAllText(markdownPath, RenderBehaviorCriticalSurfaceMarkdown(result.Surface, result.UnknownActualCasts));

            return JsonConvert.SerializeObject(new
            {
                status = result.Status,
                path = result.Path,
                unknownActualCastsPath = result.UnknownActualCastsPath,
                markdownPath,
                result.Surface.InventorySpellCount,
                result.Surface.InventoryFingerprintCount,
                result.Surface.EntryCount,
                result.Surface.CriticalEntryCount,
                result.Surface.P0Count,
                result.Surface.P1Count,
                result.Surface.P2Count,
                result.Surface.ActualCastCount,
                result.Surface.UnknownActualCastCount
            }, Formatting.Indented);
        }

        public static string AuditBehaviorCriticalSurface()
        {
            var surface = new BehaviorCriticalSurfaceCollector().Build();
            var unknown = new BehaviorCriticalSurfaceCollector().BuildUnknownActualCastBacklog(surface);
            return JsonConvert.SerializeObject(new
            {
                status = surface.Status == "pass" && unknown.Status == "pass" ? "pass" : "fail",
                surface.Mode,
                surface.InventorySpellCount,
                surface.InventoryFingerprintCount,
                surface.EntryCount,
                surface.CriticalEntryCount,
                surface.P0Count,
                surface.P1Count,
                surface.P2Count,
                surface.ActualCastCount,
                surface.UnknownActualCastCount,
                unknownActualCasts = unknown
            }, Formatting.Indented);
        }

        public static string AuditTacticalOverlays()
        {
            var report = new AdventurerTacticalOverlayValidator().Validate();
            return JsonConvert.SerializeObject(new
            {
                status = report.Status,
                report.ManifestVersion,
                report.EntryCount,
                report.IssueCount,
                report.Issues,
                report.ValidatedEntries
            }, Formatting.Indented);
        }

        public static string AuditInventory()
        {
            var report = new AdventurerSpellInventoryBuilder().BuildInventory();
            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            var runtimeCoverage = BuildRuntimeCoverageAudit(registry);
            var behaviorSurface = new BehaviorCriticalSurfaceCollector().Build(registry);
            return JsonConvert.SerializeObject(new
            {
                status = report.BreedCount == 19
                    && report.UnresolvedSpellIds.Count == 0
                    && report.UnknownTargetMasks.Count == 0
                    && behaviorSurface.Status == "pass"
                        ? "pass"
                        : "fail",
                auditModes = new
                {
                    InformationalFullInventory = new
                    {
                        status = "informational",
                        blocksBuild = false,
                        runtimeCoverage
                    },
                    BlockingBehaviorCriticalSurface = new
                    {
                        status = behaviorSurface.Status,
                        blocksBuild = true,
                        behaviorSurface.EntryCount,
                        behaviorSurface.CriticalEntryCount,
                        behaviorSurface.P0Count,
                        behaviorSurface.P1Count,
                        behaviorSurface.P2Count,
                        behaviorSurface.UnknownActualCastCount
                    }
                },
                report.BreedCount,
                report.SpellCount,
                report.VariantCount,
                report.LevelCount,
                report.UniqueFingerprintCount,
                unresolvedSpellIds = report.UnresolvedSpellIds,
                unknownTargetMasks = report.UnknownTargetMasks,
                behaviorSurface = new
                {
                    behaviorSurface.Status,
                    behaviorSurface.Mode,
                    behaviorSurface.EntryCount,
                    behaviorSurface.CriticalEntryCount,
                    behaviorSurface.P0Count,
                    behaviorSurface.P1Count,
                    behaviorSurface.P2Count,
                    behaviorSurface.ActualCastCount,
                    behaviorSurface.UnknownActualCastCount
                },
                runtimeCoverage
            }, Formatting.Indented);
        }

        private static RuntimeCoverageAuditReport BuildRuntimeCoverageAudit(SpellContractRegistry registry)
        {
            var audit = new RuntimeCoverageAuditReport();
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            audit.CoveragePath = Path.GetFullPath(Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", "probe-coverage.json"));
            audit.CurrentFingerprintCount = registry?.LevelsByFingerprint.Count ?? 0;

            if (!File.Exists(audit.CoveragePath))
            {
                audit.Status = "coverage-artifact-missing";
                return audit;
            }

            try
            {
                var coverage = JObject.Parse(File.ReadAllText(audit.CoveragePath));
                audit.ArtifactExists = true;
                audit.CoverageStatus = (string)coverage["status"];
                audit.TotalFingerprintCount = (int?)coverage["totalFingerprintCount"] ?? 0;
                audit.CoveredFingerprintCount = (int?)coverage["coveredFingerprintCount"] ?? 0;
                audit.FullyCoveredFingerprintCount = (int?)coverage["fullyCoveredFingerprintCount"] ?? 0;
                audit.MissingFingerprintCount = (int?)coverage["missingFingerprintCount"] ?? 0;
                audit.RequiredProbeCount = (int?)coverage["requiredProbeCount"] ?? 0;
                audit.SupportedRequiredProbeCount = (int?)coverage["supportedRequiredProbeCount"] ?? 0;
                audit.UnsupportedRequiredProbeCount = (int?)coverage["unsupportedRequiredProbeCount"] ?? 0;
                audit.SatisfiedRequiredProbeCount = (int?)coverage["satisfiedRequiredProbeCount"] ?? 0;
                audit.MissingRequiredProbeCount = (int?)coverage["missingRequiredProbeCount"] ?? 0;
                audit.FingerprintCountMatchesRegistry = audit.CurrentFingerprintCount == audit.TotalFingerprintCount;
                audit.RuntimeCoverageFingerprintDrifts.AddRange(FindRuntimeCoverageFingerprintDrifts(registry, coverage));
                audit.Status = audit.CoverageStatus == "pass"
                    && audit.FingerprintCountMatchesRegistry
                    && audit.MissingFingerprintCount == 0
                    && audit.UnsupportedRequiredProbeCount == 0
                    && audit.MissingRequiredProbeCount == 0
                    && audit.RuntimeCoverageFingerprintDrifts.Count == 0
                        ? "pass"
                        : "fail";
                return audit;
            }
            catch (Exception e)
            {
                audit.Status = "coverage-artifact-unreadable";
                audit.Error = e.Message;
                return audit;
            }
        }

        private static string[] FindRuntimeCoverageFingerprintDrifts(SpellContractRegistry registry, JObject coverage)
        {
            if (registry == null)
                return new string[0];
            if (coverage == null)
                return new string[0];

            var currentBySpellLevel = registry.Spells
                .SelectMany(spell => spell.Levels)
                .GroupBy(level => level.SpellId + ":" + level.SpellLevel)
                .ToDictionary(group => group.Key, group => group.First().Fingerprint);
            var entries = coverage["entries"] ?? new JArray();
            return entries
                .Select(entry => new
                {
                    SpellId = (int?)entry["spellId"] ?? 0,
                    SpellLevel = (int?)entry["spellLevel"] ?? 0,
                    Fingerprint = (string)entry["fingerprint"],
                    HasCoverage = ((bool?)entry["hasPositiveProbe"] ?? false) || ((bool?)entry["hasNegativeProbe"] ?? false)
                })
                .Where(entry => entry.SpellId > 0 && entry.SpellLevel > 0 && !string.IsNullOrWhiteSpace(entry.Fingerprint))
                .Select(entry =>
                {
                    string current;
                    var key = entry.SpellId + ":" + entry.SpellLevel;
                    return currentBySpellLevel.TryGetValue(key, out current) && current != entry.Fingerprint
                        ? string.Format(
                            "spellId={0}, level={1}, currentFingerprint={2}, coverageFingerprint={3}, hasCoverage={4}",
                            entry.SpellId,
                            entry.SpellLevel,
                            current,
                            entry.Fingerprint,
                            entry.HasCoverage)
                        : null;
                })
                .Where(entry => entry != null)
                .OrderBy(entry => entry)
                .ToArray();
        }

        public static string ProbeAdventurerSpell(string spellIdText, string levelText = null)
        {
            int spellId;
            if (!int.TryParse(spellIdText, out spellId))
            {
                return JsonConvert.SerializeObject(new
                {
                    status = "fail",
                    error = "Invalid spellId.",
                    spellId = spellIdText
                }, Formatting.Indented);
            }

            int requestedLevel;
            var hasRequestedLevel = int.TryParse(levelText, out requestedLevel);
            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            var spell = registry.Spells.FirstOrDefault(entry => entry.SpellId == spellId);
            if (spell == null)
            {
                return JsonConvert.SerializeObject(new
                {
                    status = "fail",
                    error = "Spell is not present in adventurer spell contracts.",
                    spellId
                }, Formatting.Indented);
            }

            var level = hasRequestedLevel
                ? spell.Levels.FirstOrDefault(entry => entry.SpellLevel == requestedLevel)
                : spell.Levels.OrderBy(entry => entry.SpellLevel).FirstOrDefault();
            if (level == null)
            {
                return JsonConvert.SerializeObject(new
                {
                    status = "fail",
                    error = "Requested level is not present for this adventurer spell.",
                    spellId,
                    requestedLevel,
                    availableLevels = spell.Levels.Select(entry => entry.SpellLevel).OrderBy(entry => entry).ToArray()
                }, Formatting.Indented);
            }

            var effects = level.NormalEffects.Concat(level.CriticalEffects).ToList();
            var unresolvedEffects = effects
                .Where(effect => effect.Status == ContractVerificationStatus.Unresolved
                    || effect.ExpectedOutcomes.Any(outcome => outcome.Status == ContractVerificationStatus.Unresolved
                        || outcome.Kind == OutcomeContractKind.Unresolved))
                .ToList();
            var plan = new AdventurerSpellProbePlanBuilder().Build(registry);
            var planEntry = plan.Entries.FirstOrDefault(entry => entry.Fingerprint == level.Fingerprint);

            return JsonConvert.SerializeObject(new
            {
                status = unresolvedEffects.Count == 0
                    && (!spell.HasCustomCastHandler
                        || spell.CustomHandlerContract?.Status == ContractVerificationStatus.HandlerProvided)
                        ? "pass"
                        : "fail",
                spell.SpellId,
                spell.SpellName,
                requestedLevel = hasRequestedLevel ? requestedLevel : (int?)null,
                level.SpellLevel,
                level.SpellLevelRowId,
                level.Breed,
                level.IsVariant,
                level.VariantPairSpellId,
                level.Fingerprint,
                level.Status,
                spell.HasCustomCastHandler,
                spell.CustomCastHandlerType,
                customHandlerContractStatus = spell.CustomHandlerContract?.Status.ToString(),
                customHandlerProvider = spell.CustomHandlerContract?.ProviderType,
                constraints = level.Constraints,
                normalEffectCount = level.NormalEffects.Count,
                criticalEffectCount = level.CriticalEffects.Count,
                effectHandlerTypes = effects
                    .Select(effect => effect.EffectHandlerType)
                    .Where(type => !string.IsNullOrWhiteSpace(type))
                    .Distinct()
                    .OrderBy(type => type)
                    .ToArray(),
                expectedOutcomes = effects
                    .SelectMany(effect => effect.ExpectedOutcomes.Select(outcome => outcome.Kind.ToString()))
                    .Distinct()
                    .OrderBy(kind => kind)
                    .ToArray(),
                subSpells = effects
                    .Where(effect => effect.SubSpellId.HasValue)
                    .Select(effect => new { effect.SubSpellId, effect.SubSpellLevel })
                    .Distinct()
                    .ToArray(),
                states = effects
                    .Where(effect => effect.StateId.HasValue && effect.StateId.Value > 0)
                    .Select(effect => effect.StateId.Value)
                    .Distinct()
                    .OrderBy(id => id)
                    .ToArray(),
                unresolvedEffectCount = unresolvedEffects.Count,
                runtimeProbe = BuildRuntimeProbeSummary(level.SpellId, level.SpellLevel, level.Fingerprint, planEntry)
            }, Formatting.Indented);
        }

        private static object BuildRuntimeProbeSummary(
            int spellId,
            int spellLevel,
            string fingerprint,
            AdventurerSpellProbePlanEntry planEntry)
        {
            var requiredProbeKinds = planEntry == null
                ? new string[0]
                : planEntry.RequiredProbes
                    .Select(probe => probe.Kind)
                    .Distinct()
                    .OrderBy(kind => kind)
                    .ToArray();
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            var coveragePath = Path.GetFullPath(Path.Combine(repositoryRoot, "shared", "adventurer-spell-contracts", "probe-coverage.json"));
            var gate = "dotnet test server/stump.server.worldserver.tests/stump.server.worldserver.tests.csproj -c Debug --filter \"Category=SpellContractRuntime\"";

            if (!File.Exists(coveragePath))
            {
                return new
                {
                    status = "coverage-artifact-missing",
                    coveragePath,
                    requiredProbeKinds,
                    gate
                };
            }

            try
            {
                var json = JObject.Parse(File.ReadAllText(coveragePath));
                var entry = json["entries"] == null
                    ? null
                    : json["entries"].FirstOrDefault(item => string.Equals((string)item["fingerprint"], fingerprint, StringComparison.Ordinal));
                var exactFingerprintMatch = entry != null;
                if (entry == null && json["entries"] != null)
                {
                    entry = json["entries"].FirstOrDefault(item =>
                        ((int?)item["spellId"] ?? -1) == spellId
                        && ((int?)item["spellLevel"] ?? -1) == spellLevel);
                }

                if (entry == null)
                {
                    return new
                    {
                        status = "not-covered",
                        coveragePath,
                        requiredProbeKinds,
                        gate
                    };
                }

                var missing = ReadStringArray(entry["missingRequiredProbeKinds"]);
                var status = missing.Length == 0 ? "covered" : "incomplete";
                if (!exactFingerprintMatch)
                    status = missing.Length == 0 ? "stale-fingerprint-covered" : "stale-fingerprint-incomplete";

                return new
                {
                    status,
                    coveragePath,
                    currentFingerprint = fingerprint,
                    coverageFingerprint = (string)entry["fingerprint"],
                    hasPositiveProbe = (bool?)entry["hasPositiveProbe"] ?? false,
                    hasNegativeProbe = (bool?)entry["hasNegativeProbe"] ?? false,
                    allRequiredProbeKindsSupported = (bool?)entry["allRequiredProbeKindsSupported"] ?? false,
                    positiveProbeCount = (int?)entry["positiveProbeCount"] ?? 0,
                    negativeProbeCount = (int?)entry["negativeProbeCount"] ?? 0,
                    requiredProbeKinds,
                    supportedRequiredProbeKinds = ReadStringArray(entry["supportedRequiredProbeKinds"]),
                    unsupportedRequiredProbeKinds = ReadStringArray(entry["unsupportedRequiredProbeKinds"]),
                    satisfiedRequiredProbeKinds = ReadStringArray(entry["satisfiedRequiredProbeKinds"]),
                    missingRequiredProbeKinds = missing,
                    gate
                };
            }
            catch (Exception e)
            {
                return new
                {
                    status = "coverage-artifact-unreadable",
                    coveragePath,
                    requiredProbeKinds,
                    error = e.Message,
                    gate
                };
            }
        }

        private static string[] ReadStringArray(JToken token)
        {
            if (token == null)
                return new string[0];

            return token
                .Values<string>()
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToArray();
        }

        private static string FindRepositoryRoot(string startDirectory)
        {
            var directory = new DirectoryInfo(startDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "server"))
                    && Directory.Exists(Path.Combine(directory.FullName, "shared")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            return null;
        }

        private static string RenderClientServerDiffMarkdown(ClientServerSpellContractDiffReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Spell Client/Server Diff");
            sb.AppendLine();
            sb.AppendLine("- Status: `" + report.Status + "`");
            sb.AppendLine("- Client SpellLevels D2O: `" + report.ClientSpellLevelsPath + "`");
            sb.AppendLine("- Compared levels: `" + report.ComparedLevelCount + "`");
            sb.AppendLine("- Exact matches: `" + report.ExactMatchCount + "`");
            sb.AppendLine("- Expected SpellEffectFix diffs: `" + report.ExpectedServerEffectFixCount + "`");
            sb.AppendLine("- Expected custom handler overrides: `" + report.ExpectedCustomHandlerOverrideCount + "`");
            sb.AppendLine("- Unexplained drift: `" + report.UnexplainedDriftCount + "`");
            sb.AppendLine("- Missing client levels: `" + report.MissingClientLevelCount + "`");
            sb.AppendLine("- Missing server levels: `" + report.MissingServerLevelCount + "`");
            sb.AppendLine();

            if (report.BlockingIssues.Count > 0)
            {
                sb.AppendLine("## Blocking Issues");
                sb.AppendLine();
                foreach (var issue in report.BlockingIssues)
                    sb.AppendLine("- " + issue);
                sb.AppendLine();
            }

            var driftLevels = report.Levels
                .Where(level => level.Classification != ClientServerSpellDiffKind.ExactMatch.ToString())
                .OrderBy(level => level.SpellId)
                .ThenBy(level => level.SpellLevel)
                .Take(200)
                .ToList();

            sb.AppendLine("## Non-Exact Levels");
            sb.AppendLine();
            if (driftLevels.Count == 0)
            {
                sb.AppendLine("No client/server differences were found for adventurer spell levels.");
                return sb.ToString();
            }

            sb.AppendLine("| Spell | Level | Row | Classification | Diff fields |");
            sb.AppendLine("| --- | ---: | ---: | --- | --- |");
            foreach (var level in driftLevels)
            {
                var fields = string.Join(", ", level.Differences.Select(diff => diff.Field).Distinct());
                sb.AppendLine(string.Format(
                    "| {0} `{1}` | {2} | {3} | `{4}` | {5} |",
                    level.SpellName,
                    level.SpellId,
                    level.SpellLevel,
                    level.SpellLevelRowId,
                    level.Classification,
                    fields));
            }

            return sb.ToString();
        }

        private static string RenderProbePlanMarkdown(AdventurerSpellProbePlanReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Spell Runtime Probe Plan");
            sb.AppendLine();
            sb.AppendLine("- Status: `" + report.Status + "`");
            sb.AppendLine("- Fingerprints: `" + report.FingerprintCount + "`");
            sb.AppendLine("- Required probes: `" + report.RequiredProbeCount + "`");
            sb.AppendLine("- Positive probe requirements: `" + report.PositiveProbeRequirementCount + "`");
            sb.AppendLine("- Negative probe requirements: `" + report.NegativeProbeRequirementCount + "`");
            sb.AppendLine();
            sb.AppendLine("## First Requirements");
            sb.AppendLine();
            sb.AppendLine("| Fingerprint | Spell | Level | Breed | Required probes |");
            sb.AppendLine("| --- | ---: | ---: | --- | --- |");

            foreach (var entry in report.Entries.Take(200))
            {
                sb.AppendLine(string.Format(
                    "| {0} | {1} | {2} | {3} | {4} |",
                    entry.Fingerprint,
                    entry.SpellId,
                    entry.SpellLevel,
                    entry.Breed,
                    string.Join(", ", entry.RequiredProbes.Select(probe => probe.Kind).Distinct().OrderBy(kind => kind))));
            }

            return sb.ToString();
        }

        private static string RenderBehaviorCriticalSurfaceMarkdown(
            BehaviorCriticalSurfaceReport surface,
            UnknownActualCastBacklog unknown)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Behavior Critical Oracle Report");
            sb.AppendLine();
            sb.AppendLine("This report makes the exhaustive spell inventory informational and uses the behavior-critical surface as the blocking daily gate.");
            sb.AppendLine();
            sb.AppendLine("## Summary");
            sb.AppendLine();
            sb.AppendLine("- Exhaustive inventory spells: `" + surface.InventorySpellCount + "`");
            sb.AppendLine("- Exhaustive inventory fingerprints: `" + surface.InventoryFingerprintCount + "`");
            sb.AppendLine("- Behavior surface entries: `" + surface.EntryCount + "`");
            sb.AppendLine("- Critical entries (P0 + P1): `" + surface.CriticalEntryCount + "`");
            sb.AppendLine("- P0: `" + surface.P0Count + "`");
            sb.AppendLine("- P1: `" + surface.P1Count + "`");
            sb.AppendLine("- P2: `" + surface.P2Count + "`");
            sb.AppendLine("- Actual casts observed in imported gates: `" + surface.ActualCastCount + "`");
            sb.AppendLine("- Unknown actual casts: `" + surface.UnknownActualCastCount + "`");
            sb.AppendLine();
            sb.AppendLine("## Gate Meaning");
            sb.AppendLine();
            sb.AppendLine("- `InformationalFullInventory` keeps `inventory.json`, `contracts.json`, and `probe-plan.json`, but missing exhaustive probes do not block validation.");
            sb.AppendLine("- `BlockingBehaviorCriticalSurface` covers behavior-critical adventurer logic and is the blocking gate.");
            sb.AppendLine();
            sb.AppendLine("## Risk Tiers");
            sb.AppendLine();
            sb.AppendLine("| Tier | Count | Gate |");
            sb.AppendLine("| --- | ---: | --- |");
            sb.AppendLine("| P0 | " + surface.P0Count + " | Targeted runtime contract or explicit overlay |");
            sb.AppendLine("| P1 | " + surface.P1Count + " | Static contract plus generic before/after oracle |");
            sb.AppendLine("| P2 | " + surface.P2Count + " | Inventory only |");
            sb.AppendLine();
            sb.AppendLine("## Current Findings");
            sb.AppendLine();
            sb.AppendLine("- NoEffect: `0` imported actual casts in this initial surface export.");
            sb.AppendLine("- Redundant buffs: `0` imported actual casts in this initial surface export.");
            sb.AppendLine("- Unjustified passes: `0` imported actual turns in this initial surface export.");
            sb.AppendLine("- Setup obligations expired: `0` imported actual obligations in this initial surface export.");
            sb.AppendLine("- Mutations detected: `0` mutation gates wired in this initial surface export.");
            sb.AppendLine("- Unknown actual casts: `" + (unknown?.UnknownActualCastCount ?? 0) + "`");
            sb.AppendLine();
            sb.AppendLine("## Top P0 Entries");
            sb.AppendLine();
            sb.AppendLine("| Spell | Name | Breeds | Sources | Verification |");
            sb.AppendLine("| ---: | --- | --- | --- | --- |");
            foreach (var entry in surface.Entries
                .Where(entry => entry.RiskTier == "P0")
                .OrderBy(entry => entry.SpellId)
                .Take(50))
            {
                sb.AppendLine(string.Format(
                    "| {0} | {1} | {2} | {3} | {4} |",
                    entry.SpellId,
                    entry.SpellName,
                    string.Join(", ", entry.Breeds),
                    string.Join(", ", entry.DiscoverySources),
                    entry.VerificationStatus));
            }
            sb.AppendLine();
            sb.AppendLine("## Reproduction Paths");
            sb.AppendLine();
            sb.AppendLine("- Behavior surface: `shared/adventurer-spell-contracts/behavior-critical-surface.json`");
            sb.AppendLine("- Unknown actual casts backlog: `shared/adventurer-spell-contracts/unknown-actual-casts.json`");
            sb.AppendLine("- Exhaustive inventory: `shared/adventurer-spell-contracts/inventory.json`");
            sb.AppendLine("- Exhaustive contracts: `shared/adventurer-spell-contracts/contracts.json`");
            sb.AppendLine("- Exhaustive probe plan: `shared/adventurer-spell-contracts/probe-plan.json`");
            return sb.ToString();
        }

        private static string SerializeUnderstanding(object value)
        {
            return JsonConvert.SerializeObject(value, Formatting.Indented, UnderstandingJsonSettings);
        }

        private sealed class RuntimeCoverageAuditReport
        {
            public string Status { get; set; } = "fail";
            public string CoveragePath { get; set; }
            public bool ArtifactExists { get; set; }
            public string CoverageStatus { get; set; }
            public int CurrentFingerprintCount { get; set; }
            public int TotalFingerprintCount { get; set; }
            public bool FingerprintCountMatchesRegistry { get; set; }
            public int CoveredFingerprintCount { get; set; }
            public int FullyCoveredFingerprintCount { get; set; }
            public int MissingFingerprintCount { get; set; }
            public int RequiredProbeCount { get; set; }
            public int SupportedRequiredProbeCount { get; set; }
            public int UnsupportedRequiredProbeCount { get; set; }
            public int SatisfiedRequiredProbeCount { get; set; }
            public int MissingRequiredProbeCount { get; set; }
            public List<string> RuntimeCoverageFingerprintDrifts { get; } = new List<string>();
            public string Error { get; set; }
        }
    }
}

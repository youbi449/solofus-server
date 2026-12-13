using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.RotationCoverage
{
    public sealed class RuntimeRotationCoverageEntry
    {
        public string Breed { get; set; }
        public string Element { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string VariantProfile { get; set; }
        public RotationCoverageStatus Status { get; set; }
        public bool Blocking { get; set; }
        public List<string> Reasons { get; } = new List<string>();
        public List<string> EvidenceReports { get; } = new List<string>();
    }

    public sealed class RuntimeRotationCoverageReport
    {
        public string Status { get; set; }
        public string Mode { get; set; } = "RuntimeConfiguredRotationCoverage";
        public string WorldServerDllHash { get; set; }
        public string SourceDirectory { get; set; }
        public int ExpectedBreedCount { get; set; } = 19;
        public int ExpectedBreedElementCount { get; set; } = 76;
        public int ExpectedRouteProfileCount { get; set; } = 152;
        public int RuntimeReportCount { get; set; }
        public int MatrixReportCount { get; set; }
        public int BreedCount { get; set; }
        public int BreedElementCount { get; set; }
        public int RouteProfileCount { get; set; }
        public int BaseRouteProfileCount { get; set; }
        public int AlternateRouteProfileCount { get; set; }
        public int RouteSpellMentionCount { get; set; }
        public int EntryCount { get; set; }
        public int ObservedUsefulCount { get; set; }
        public int CorrectlyRejectedCount { get; set; }
        public int MissingBehaviorCount { get; set; }
        public int UnknownSpellCount { get; set; }
        public int BlockingIssueCount { get; set; }
        public List<string> MatrixSourceReports { get; } = new List<string>();
        public List<string> MissingRouteProfiles { get; } = new List<string>();
        public List<string> BlockingIssues { get; } = new List<string>();
        public List<RuntimeRotationCoverageEntry> Entries { get; } = new List<RuntimeRotationCoverageEntry>();
    }

    /// <summary>
    /// Audits the element routes that CombatRuntime actually loaded for the
    /// final base/alternate matrices.  This deliberately does not consume the
    /// pre-2.73 Docs/rotations or Reports/adventurer-ai markdown snapshots.
    /// </summary>
    public sealed class RuntimeRotationCoverage
    {
        private static readonly string[] s_elements = { "Fire", "Water", "Earth", "Air" };
        private static readonly string[] s_profiles = { "base", "alternate" };

        public RuntimeRotationCoverageReport Build(string runtimeDirectory, string expectedDllHash = null)
        {
            var inventory = new AdventurerSpellInventoryBuilder().BuildInventory();
            return Build(runtimeDirectory, expectedDllHash ?? ComputeCurrentAssemblyHash(), inventory);
        }

        internal RuntimeRotationCoverageReport Build(
            string runtimeDirectory,
            string expectedDllHash,
            AdventurerSpellInventoryReport inventory)
        {
            var directory = Path.GetFullPath(runtimeDirectory ?? string.Empty);
            var hash = NormalizeHash(expectedDllHash);
            var report = new RuntimeRotationCoverageReport
            {
                WorldServerDllHash = hash,
                SourceDirectory = directory
            };

            if (inventory == null || inventory.Breeds.Count != report.ExpectedBreedCount)
            {
                report.BlockingIssues.Add("fresh 2.73 inventory must contain exactly 19 Adventurer breeds");
                return FinalizeReport(report);
            }

            if (string.IsNullOrWhiteSpace(hash) || hash == "unavailable")
            {
                report.BlockingIssues.Add("current WorldServer DLL SHA256 is unavailable");
                return FinalizeReport(report);
            }

            if (!Directory.Exists(directory))
            {
                report.BlockingIssues.Add("combat runtime report directory does not exist: " + directory);
                return FinalizeReport(report);
            }

            var roots = BuildBreedRootCatalog(inventory);
            var files = Directory.GetFiles(directory, "*.json");
            var parsed = new List<ParsedRuntimeReport>();
            foreach (var path in files)
            {
                ParsedRuntimeReport runtime;
                if (TryParseRuntimeReport(path, hash, out runtime))
                    parsed.Add(runtime);
            }

            report.RuntimeReportCount = parsed.Count;
            var matrixReports = parsed.Where(runtime => runtime.IsMatrixSource).ToList();
            report.MatrixReportCount = matrixReports.Count;
            report.MatrixSourceReports.AddRange(matrixReports
                .Select(runtime => runtime.Path)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase));

            var routes = new Dictionary<string, RouteProfile>(StringComparer.OrdinalIgnoreCase);
            foreach (var runtime in matrixReports)
            {
                foreach (var run in runtime.Runs)
                {
                    var matchingActors = AlliedCoverageActors(run)
                        .Where(coverageActor => string.Equals(
                            ReadString(coverageActor, "Breed"),
                            runtime.BreedName,
                            StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (matchingActors.Count != 1)
                    {
                        report.BlockingIssues.Add(string.Format(
                            "matrix report {0} expected exactly one allied {1} coverage actor, found {2}",
                            runtime.Path,
                            runtime.BreedName ?? "?",
                            matchingActors.Count));
                        continue;
                    }

                    var actor = matchingActors[0];
                    var breed = ReadString(actor, "Breed");
                    var element = NormalizeElement(ReadString(actor, "Element"));
                    if (string.IsNullOrWhiteSpace(breed) || !s_elements.Contains(element))
                        continue;

                    var ids = ReadIntArray(actor["DominantElementSpellIds"]);
                    var learned = new HashSet<int>(AsArray(actor["LearnedSpells"])
                        .OfType<JObject>()
                        .Select(spell => ReadInt(spell, "SpellId"))
                        .Where(spellId => spellId > 0));
                    foreach (var routeSpellId in ids.Where(spellId => !learned.Contains(spellId)))
                    {
                        report.BlockingIssues.Add(string.Format(
                            "runtime route {0}/{1}/{2} contains unlearned spell {3}",
                            breed,
                            element,
                            runtime.VariantProfile,
                            routeSpellId));
                    }

                    var routeKey = ProfileKey(breed, element, runtime.VariantProfile);
                    RouteProfile existing;
                    if (routes.TryGetValue(routeKey, out existing))
                    {
                        if (!existing.SpellIds.SequenceEqual(ids))
                        {
                            report.BlockingIssues.Add(string.Format(
                                "runtime route drift for {0}: {1} vs {2}",
                                routeKey,
                                string.Join(",", existing.SpellIds),
                                string.Join(",", ids)));
                        }
                        existing.SourceReports.Add(runtime.Path);
                        continue;
                    }

                    routes[routeKey] = new RouteProfile
                    {
                        Breed = breed,
                        Element = element,
                        VariantProfile = runtime.VariantProfile,
                        SpellIds = ids,
                        SourceReports = new List<string> { runtime.Path }
                    };
                }
            }

            var expectedBreeds = inventory.Breeds
                .Select(breed => breed.BreedName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            foreach (var breed in expectedBreeds)
            {
                foreach (var element in s_elements)
                {
                    foreach (var profile in s_profiles)
                    {
                        var key = ProfileKey(breed, element, profile);
                        RouteProfile route;
                        if (!routes.TryGetValue(key, out route))
                        {
                            report.MissingRouteProfiles.Add(key);
                            continue;
                        }

                        if (route.SpellIds.Count == 0)
                            report.BlockingIssues.Add("runtime route is empty for " + key);
                    }
                }
            }

            report.RouteProfileCount = routes.Count;
            report.BaseRouteProfileCount = routes.Values.Count(route => route.VariantProfile == "base");
            report.AlternateRouteProfileCount = routes.Values.Count(route => route.VariantProfile == "alternate");
            report.BreedCount = routes.Values.Select(route => route.Breed).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            report.BreedElementCount = routes.Values
                .Select(route => route.Breed + "|" + route.Element)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            report.RouteSpellMentionCount = routes.Values.Sum(route => route.SpellIds.Count);

            if (report.MissingRouteProfiles.Count > 0)
                report.BlockingIssues.Add(report.MissingRouteProfiles.Count + " required base/alternate route profile(s) are missing");
            if (report.BreedCount != report.ExpectedBreedCount)
                report.BlockingIssues.Add("runtime route breed count is " + report.BreedCount + ", expected 19");
            if (report.BreedElementCount != report.ExpectedBreedElementCount)
                report.BlockingIssues.Add("runtime breed-element route count is " + report.BreedElementCount + ", expected 76");
            if (report.RouteProfileCount != report.ExpectedRouteProfileCount)
                report.BlockingIssues.Add("runtime route profile count is " + report.RouteProfileCount + ", expected 152");
            if (report.BaseRouteProfileCount != 76)
                report.BlockingIssues.Add("base route profile count is " + report.BaseRouteProfileCount + ", expected 76");
            if (report.AlternateRouteProfileCount != 76)
                report.BlockingIssues.Add("alternate route profile count is " + report.AlternateRouteProfileCount + ", expected 76");

            var evidence = BuildBehaviorEvidence(parsed);
            foreach (var route in routes.Values
                .OrderBy(value => value.Breed, StringComparer.OrdinalIgnoreCase)
                .ThenBy(value => value.Element, StringComparer.OrdinalIgnoreCase)
                .ThenBy(value => value.VariantProfile, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var spellId in route.SpellIds)
                {
                    var entry = new RuntimeRotationCoverageEntry
                    {
                        Breed = route.Breed,
                        Element = route.Element,
                        VariantProfile = route.VariantProfile,
                        SpellId = spellId
                    };

                    AdventurerSpellInventoryEntry root;
                    var rootKey = BreedSpellKey(route.Breed, spellId);
                    if (!roots.TryGetValue(rootKey, out root))
                    {
                        entry.Status = RotationCoverageStatus.DocUnknownSpell;
                        entry.Blocking = true;
                        entry.Reasons.Add("runtime route spell is absent from the breed's fresh 2.73 selectable-root inventory");
                    }
                    else
                    {
                        entry.SpellName = root.SpellName;
                        BehaviorEvidence proof;
                        var evidenceKey = RouteSpellKey(route.Breed, route.Element, route.VariantProfile, spellId);
                        if (evidence.TryGetValue(evidenceKey, out proof) && proof.Useful)
                        {
                            entry.Status = RotationCoverageStatus.ObservedUseful;
                            entry.Reasons.Add("same-DLL runtime observed a useful cast for this exact breed/element/profile route");
                            entry.EvidenceReports.AddRange(proof.Reports.OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
                        }
                        else if (evidence.TryGetValue(evidenceKey, out proof) && proof.Rejected)
                        {
                            entry.Status = RotationCoverageStatus.RejectedByRule;
                            entry.Reasons.Add("same-DLL runtime recorded a concrete rejection for this exact breed/element/profile route");
                            entry.Reasons.AddRange(proof.RejectionReasons.OrderBy(reason => reason, StringComparer.OrdinalIgnoreCase));
                            entry.EvidenceReports.AddRange(proof.Reports.OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
                        }
                        else
                        {
                            entry.Status = RotationCoverageStatus.NeedsScenario;
                            entry.Blocking = true;
                            entry.Reasons.Add("actual runtime route spell has neither a useful cast nor a concrete rejection in this exact breed/element/profile route");
                        }
                    }

                    report.Entries.Add(entry);
                }
            }

            return FinalizeReport(report);
        }

        public static string Serialize(RuntimeRotationCoverageReport report)
        {
            return JsonConvert.SerializeObject(report, Formatting.Indented, new JsonSerializerSettings
            {
                Converters = new List<JsonConverter> { new StringEnumConverter() },
                NullValueHandling = NullValueHandling.Ignore
            });
        }

        public static string RenderMarkdown(RuntimeRotationCoverageReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Runtime Rotation Coverage");
            sb.AppendLine();
            sb.AppendLine("- Status: `" + report.Status + "`");
            sb.AppendLine("- Mode: `" + report.Mode + "`");
            sb.AppendLine("- WorldServer SHA256: `" + report.WorldServerDllHash + "`");
            sb.AppendLine("- Runtime reports: `" + report.RuntimeReportCount + "`");
            sb.AppendLine("- Matrix reports: `" + report.MatrixReportCount + "`");
            sb.AppendLine("- Breeds: `" + report.BreedCount + "/19`");
            sb.AppendLine("- Breed-elements: `" + report.BreedElementCount + "/76`");
            sb.AppendLine("- Route profiles: `" + report.RouteProfileCount + "/152` (base `" + report.BaseRouteProfileCount + "/76`, alternate `" + report.AlternateRouteProfileCount + "/76`)");
            sb.AppendLine("- Route spell mentions: `" + report.RouteSpellMentionCount + "`");
            sb.AppendLine("- Entries: `" + report.EntryCount + "`");
            sb.AppendLine("- Observed useful: `" + report.ObservedUsefulCount + "`");
            sb.AppendLine("- Correctly rejected: `" + report.CorrectlyRejectedCount + "`");
            sb.AppendLine("- Missing behavior: `" + report.MissingBehaviorCount + "`");
            sb.AppendLine("- Unknown route spells: `" + report.UnknownSpellCount + "`");
            sb.AppendLine("- Blocking issues: `" + report.BlockingIssueCount + "`");
            sb.AppendLine();

            if (report.BlockingIssues.Count > 0)
            {
                sb.AppendLine("## Blocking Issues");
                sb.AppendLine();
                foreach (var issue in report.BlockingIssues.Take(100))
                    sb.AppendLine("- " + issue);
                sb.AppendLine();
            }

            foreach (var breed in report.Entries.GroupBy(entry => entry.Breed).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine("## " + breed.Key);
                sb.AppendLine();
                sb.AppendLine("| Spell | Element | Profile | Status | Evidence |");
                sb.AppendLine("| ---: | --- | --- | --- | --- |");
                foreach (var entry in breed.OrderBy(entry => entry.Element).ThenBy(entry => entry.SpellId))
                {
                    sb.AppendLine(string.Format(
                        "| {0} `{1}` | {2} | {3} | `{4}` | {5} |",
                        entry.SpellId,
                        EscapeMarkdown(entry.SpellName ?? "?"),
                        entry.Element,
                        entry.VariantProfile,
                        entry.Status,
                        EscapeMarkdown(string.Join("; ", entry.Reasons))));
                }
                sb.AppendLine();
            }

            return sb.ToString();
        }

        internal static string ComputeCurrentAssemblyHash()
        {
            try
            {
                var path = typeof(RuntimeRotationCoverage).Assembly.Location;
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    return "unavailable";

                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                    return string.Concat(sha.ComputeHash(stream).Select(value => value.ToString("x2")));
            }
            catch
            {
                return "unavailable";
            }
        }

        private static RuntimeRotationCoverageReport FinalizeReport(RuntimeRotationCoverageReport report)
        {
            report.EntryCount = report.Entries.Count;
            report.ObservedUsefulCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.ObservedUseful);
            report.CorrectlyRejectedCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.RejectedByRule);
            report.MissingBehaviorCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.NeedsScenario);
            report.UnknownSpellCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.DocUnknownSpell);
            report.BlockingIssues.AddRange(report.Entries
                .Where(entry => entry.Blocking)
                .Select(entry => string.Format(
                    "{0}/{1}/{2} {3} `{4}`: {5}",
                    entry.Breed,
                    entry.Element,
                    entry.VariantProfile,
                    entry.SpellId,
                    entry.SpellName ?? "?",
                    string.Join("; ", entry.Reasons))));
            var distinct = report.BlockingIssues
                .Where(issue => !string.IsNullOrWhiteSpace(issue))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            report.BlockingIssues.Clear();
            report.BlockingIssues.AddRange(distinct);
            report.BlockingIssueCount = report.BlockingIssues.Count;
            report.Status = report.BlockingIssueCount == 0
                && report.EntryCount > 0
                && report.RouteProfileCount == report.ExpectedRouteProfileCount
                ? "pass"
                : "fail";
            return report;
        }

        private static Dictionary<string, AdventurerSpellInventoryEntry> BuildBreedRootCatalog(AdventurerSpellInventoryReport inventory)
        {
            var result = new Dictionary<string, AdventurerSpellInventoryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var spell in inventory.Spells)
            {
                foreach (var coverage in spell.Coverage.Where(coverage =>
                    coverage != null
                    && string.Equals(coverage.Source, "breed", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(coverage.BreedName)))
                {
                    result[BreedSpellKey(coverage.BreedName, spell.SpellId)] = spell;
                }
            }
            return result;
        }

        private static Dictionary<string, BehaviorEvidence> BuildBehaviorEvidence(IEnumerable<ParsedRuntimeReport> reports)
        {
            var result = new Dictionary<string, BehaviorEvidence>(StringComparer.OrdinalIgnoreCase);
            foreach (var runtime in reports)
            {
                foreach (var run in runtime.Runs)
                {
                    var allies = AlliedCoverageActors(run)
                        .GroupBy(actor => ReadDouble(actor, "ActorId"))
                        .ToDictionary(group => group.Key, group => BuildActorScope(group.First()));

                    foreach (var action in AsArray(run["Actions"]).OfType<JObject>())
                    {
                        ActorScope actor;
                        if (!allies.TryGetValue(ReadDouble(action, "ActorId"), out actor))
                            continue;
                        var spellId = ReadInt(action, "SpellId");
                        if (!actor.RouteSpellIds.Contains(spellId) || !actor.LearnedSpellIds.Contains(spellId))
                            continue;
                        if (!string.Equals(ReadString(action, "Kind"), "spell", StringComparison.OrdinalIgnoreCase)
                            || !string.Equals(ReadString(action, "Outcome"), "useful", StringComparison.OrdinalIgnoreCase)
                            || !ReadBool(action, "HasObservedUsefulEffect"))
                            continue;

                        var proof = GetEvidence(result, actor, runtime.VariantProfile, spellId);
                        proof.Useful = true;
                        proof.Reports.Add(runtime.Path);
                    }

                    foreach (var turn in AsArray(run["Turns"]).OfType<JObject>())
                    {
                        if (!ReadBool(turn, "Analyzed"))
                            continue;
                        ActorScope actor;
                        if (!allies.TryGetValue(ReadDouble(turn, "ActorId"), out actor))
                            continue;

                        foreach (var rejection in AsArray(turn["SpellRejections"]).OfType<JObject>())
                        {
                            var spellId = ReadInt(rejection, "SpellId");
                            var reasons = AsArray(rejection["Reasons"])
                                .Values<string>()
                                .Where(reason => !string.IsNullOrWhiteSpace(reason))
                                .ToArray();
                            if (!actor.RouteSpellIds.Contains(spellId)
                                || !actor.LearnedSpellIds.Contains(spellId)
                                || ReadInt(rejection, "CandidateCount") <= 0
                                || reasons.Length == 0)
                                continue;

                            var proof = GetEvidence(result, actor, runtime.VariantProfile, spellId);
                            proof.Rejected = true;
                            proof.Reports.Add(runtime.Path);
                            foreach (var reason in reasons)
                                proof.RejectionReasons.Add(reason);
                        }
                    }
                }
            }
            return result;
        }

        private static ActorScope BuildActorScope(JObject actor)
        {
            return new ActorScope
            {
                Breed = ReadString(actor, "Breed"),
                Element = NormalizeElement(ReadString(actor, "Element")),
                RouteSpellIds = new HashSet<int>(ReadIntArray(actor["DominantElementSpellIds"])),
                LearnedSpellIds = new HashSet<int>(AsArray(actor["LearnedSpells"])
                    .OfType<JObject>()
                    .Select(spell => ReadInt(spell, "SpellId"))
                    .Where(spellId => spellId > 0))
            };
        }

        private static BehaviorEvidence GetEvidence(
            Dictionary<string, BehaviorEvidence> evidence,
            ActorScope actor,
            string variantProfile,
            int spellId)
        {
            var key = RouteSpellKey(actor.Breed, actor.Element, variantProfile, spellId);
            BehaviorEvidence value;
            if (!evidence.TryGetValue(key, out value))
            {
                value = new BehaviorEvidence();
                evidence[key] = value;
            }
            return value;
        }

        private static bool TryParseRuntimeReport(string path, string expectedDllHash, out ParsedRuntimeReport parsed)
        {
            parsed = null;
            JObject root;
            try
            {
                root = JObject.Parse(File.ReadAllText(path));
            }
            catch
            {
                return false;
            }

            if (!string.Equals(ReadString(root, "Verdict"), "pass", StringComparison.OrdinalIgnoreCase)
                || AsArray(root["Violations"]).Count > 0)
                return false;

            var strictRuns = AsArray(root["Runs"])
                .OfType<JObject>()
                .Where(run => IsStrictRun(run, expectedDllHash))
                .ToList();
            if (strictRuns.Count == 0)
                return false;

            var options = root["Options"] as JObject;
            var profile = NormalizeProfile(ReadString(options, "VariantProfile"));
            if (profile != "base" && profile != "alternate")
                return false;
            var allRuns = AsArray(root["Runs"]).OfType<JObject>().ToList();
            var isMatrix = options != null
                && ReadBool(options, "AllElements")
                && allRuns.Count == 4
                && strictRuns.Count == allRuns.Count
                && (profile == "base" || profile == "alternate")
                && (profile != "alternate" || IsLegitimateAlternateMatrix(options));

            parsed = new ParsedRuntimeReport
            {
                Path = path,
                VariantProfile = profile,
                BreedName = ReadString(options, "BreedName"),
                IsMatrixSource = isMatrix,
                Runs = strictRuns
            };
            return true;
        }

        private static bool IsStrictRun(JObject run, string expectedDllHash)
        {
            return run != null
                && string.Equals(ReadString(run, "Verdict"), "pass", StringComparison.OrdinalIgnoreCase)
                && string.Equals(ReadString(run, "ProofClass"), "FULL", StringComparison.OrdinalIgnoreCase)
                && string.Equals(ReadString(run, "TeamVerdict"), "FULL", StringComparison.OrdinalIgnoreCase)
                && string.Equals(NormalizeHash(ReadString(run, "WorldServerDllHash")), expectedDllHash, StringComparison.OrdinalIgnoreCase)
                && !ReadBool(run, "TechnicalError")
                && ReadInt(run, "SerializationErrors") == 0
                && AsArray(run["Violations"]).Count == 0;
        }

        private static bool IsLegitimateAlternateMatrix(JObject options)
        {
            return string.Equals(ReadString(options, "OpponentBreedName"), "Iop", StringComparison.OrdinalIgnoreCase)
                && string.Equals(ReadString(options, "OpponentElementName"), "Earth", StringComparison.OrdinalIgnoreCase)
                && ReadInt(options, "OpponentLevel") == 200;
        }

        private static IEnumerable<JObject> AlliedCoverageActors(JObject run)
        {
            return AsArray(run?["SpellCoverageActors"])
                .OfType<JObject>()
                .Where(actor => ReadBool(actor, "Allied"));
        }

        private static List<int> ReadIntArray(JToken token)
        {
            return AsArray(token)
                .Values<int>()
                .Where(value => value > 0)
                .Distinct()
                .ToList();
        }

        private static JArray AsArray(JToken token)
        {
            return token as JArray ?? new JArray();
        }

        private static string ReadString(JObject value, string property)
        {
            return value == null ? null : (string)value[property];
        }

        private static int ReadInt(JObject value, string property)
        {
            return value == null ? 0 : (int?)value[property] ?? 0;
        }

        private static double ReadDouble(JObject value, string property)
        {
            return value == null ? 0d : (double?)value[property] ?? 0d;
        }

        private static bool ReadBool(JObject value, string property)
        {
            return value != null && ((bool?)value[property] ?? false);
        }

        private static string ProfileKey(string breed, string element, string profile)
        {
            return (breed ?? "?") + "/" + (element ?? "?") + "/" + (profile ?? "?");
        }

        private static string BreedSpellKey(string breed, int spellId)
        {
            return (breed ?? "?") + "|" + spellId;
        }

        private static string RouteSpellKey(string breed, string element, string profile, int spellId)
        {
            return ProfileKey(breed, element, profile) + "|" + spellId;
        }

        private static string NormalizeProfile(string profile)
        {
            return string.IsNullOrWhiteSpace(profile) ? null : profile.Trim().ToLowerInvariant();
        }

        private static string NormalizeElement(string element)
        {
            if (string.IsNullOrWhiteSpace(element))
                return null;
            var value = element.Trim();
            foreach (var expected in s_elements)
            {
                if (string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
                    return expected;
            }
            return value;
        }

        private static string NormalizeHash(string hash)
        {
            return string.IsNullOrWhiteSpace(hash) ? null : hash.Trim().ToLowerInvariant();
        }

        private static string EscapeMarkdown(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "" : value.Replace("|", "\\|");
        }

        private sealed class ParsedRuntimeReport
        {
            public string Path { get; set; }
            public string VariantProfile { get; set; }
            public string BreedName { get; set; }
            public bool IsMatrixSource { get; set; }
            public List<JObject> Runs { get; set; } = new List<JObject>();
        }

        private sealed class RouteProfile
        {
            public string Breed { get; set; }
            public string Element { get; set; }
            public string VariantProfile { get; set; }
            public List<int> SpellIds { get; set; } = new List<int>();
            public List<string> SourceReports { get; set; } = new List<string>();
        }

        private sealed class ActorScope
        {
            public string Breed { get; set; }
            public string Element { get; set; }
            public HashSet<int> RouteSpellIds { get; set; } = new HashSet<int>();
            public HashSet<int> LearnedSpellIds { get; set; } = new HashSet<int>();
        }

        private sealed class BehaviorEvidence
        {
            public bool Useful { get; set; }
            public bool Rejected { get; set; }
            public HashSet<string> RejectionReasons { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Reports { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}

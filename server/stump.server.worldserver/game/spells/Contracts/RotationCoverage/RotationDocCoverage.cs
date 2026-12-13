using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Contracts.Understanding;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.RotationCoverage
{
    public enum RotationCoverageStatus
    {
        NeedsScenario,
        ObservedUseful,
        ObservedNoEffect,
        RejectedByRule,
        PayloadOnly,
        LegalButNeverChosen,
        DocUnknownSpell
    }

    public sealed class RotationDocSpellEntry
    {
        public PlayableBreedEnum Breed { get; set; }
        public string SourcePath { get; set; }
        public string Element { get; set; }
        public int SpellId { get; set; }
        public string DocumentedName { get; set; }
        public string DocumentedRole { get; set; }
        public int TacticalOrder { get; set; }
        public string SourceKind { get; set; }
    }

    public sealed class RotationRuntimeObservation
    {
        public PlayableBreedEnum Breed { get; set; }
        public string ScenarioName { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string Outcome { get; set; }
        public bool Useful { get; set; }
        public bool NoEffect { get; set; }
        public bool FailedCast { get; set; }
        public bool LegalPositiveButNotChosen { get; set; }
        public string TraceJsonPath { get; set; }
        public string TraceMarkdownPath { get; set; }
    }

    public sealed class RotationCoverageEntry
    {
        public PlayableBreedEnum Breed { get; set; }
        public string Element { get; set; }
        public int SpellId { get; set; }
        public string DocumentedName { get; set; }
        public string ContractName { get; set; }
        public string DocumentedRole { get; set; }
        public int TacticalOrder { get; set; }
        public RotationCoverageStatus Status { get; set; }
        public bool Blocking { get; set; }
        public bool KnownByRegistry { get; set; }
        public bool PayloadOnly { get; set; }
        public bool BehaviorCritical { get; set; }
        public List<string> Reasons { get; } = new List<string>();
        public List<RotationRuntimeObservation> Observations { get; } = new List<RotationRuntimeObservation>();
    }

    public sealed class RotationCoverageReport
    {
        public string Status { get; set; }
        public string Mode { get; set; } = "AuditFirstRotationCoverage";
        public int BreedCount { get; set; }
        public int DocumentedSpellMentionCount { get; set; }
        public int EntryCount { get; set; }
        public int BlockingIssueCount { get; set; }
        public int ObservedUsefulCount { get; set; }
        public int ObservedNoEffectCount { get; set; }
        public int NeedsScenarioCount { get; set; }
        public int PayloadOnlyCount { get; set; }
        public List<string> BlockingIssues { get; } = new List<string>();
        public List<RotationCoverageEntry> Entries { get; } = new List<RotationCoverageEntry>();
    }

    public sealed class RotationDocCoverage
    {
        private static readonly Regex HeaderRegex = new Regex(@"^\s*##\s+Rotation\s+(.+?)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex NumberedSpellRegex = new Regex(
            @"^\s*\d+\.\s+(?:\*\*)?(.+?)(?:\*\*)?\s*\((?:ID\s*:\s*)?(\d+)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex InlineSpellRegex = new Regex(
            @"(?<name>[^,|()]+?)\s*\((?:ID\s*:\s*)?(?<id>\d+)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ReportSpellCellRegex = new Regex(
            @"^(?<name>.+?)\s*\(`(?<id>\d+)`\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public RotationCoverageReport BuildReport(
            string rotationsDirectory = null,
            IEnumerable<RotationRuntimeObservation> runtimeObservations = null)
        {
            var docs = ParseRotations(rotationsDirectory).ToList();
            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            var understanding = new SpellUnderstandingBuilder(registry).BuildAll();
            var behaviorSurface = new BehaviorCriticalSurfaceCollector().Build(registry);
            var observations = (runtimeObservations ?? Enumerable.Empty<RotationRuntimeObservation>()).ToList();

            var spellsById = registry.Spells
                .GroupBy(spell => spell.SpellId)
                .ToDictionary(group => group.Key, group => group.First());
            var payloadSpellIds = BuildPayloadSpellIdSet(understanding);
            var criticalSpellIds = new HashSet<int>(behaviorSurface.Entries.Select(entry => entry.SpellId));

            var report = new RotationCoverageReport
            {
                BreedCount = docs.Select(entry => entry.Breed).Distinct().Count(),
                DocumentedSpellMentionCount = docs.Count
            };

            foreach (var doc in docs
                .GroupBy(entry => new { entry.Breed, entry.SpellId, Element = NormalizeElement(entry.Element) })
                .Select(group => group.OrderBy(entry => entry.TacticalOrder <= 0 ? int.MaxValue : entry.TacticalOrder).First())
                .OrderBy(entry => entry.Breed)
                .ThenBy(entry => NormalizeElement(entry.Element))
                .ThenBy(entry => entry.TacticalOrder <= 0 ? int.MaxValue : entry.TacticalOrder)
                .ThenBy(entry => entry.SpellId))
            {
                SpellMechanicalContract contract;
                spellsById.TryGetValue(doc.SpellId, out contract);
                var matchingObservations = observations
                    .Where(obs => obs.Breed == doc.Breed && obs.SpellId == doc.SpellId)
                    .ToList();

                var entry = new RotationCoverageEntry
                {
                    Breed = doc.Breed,
                    Element = NormalizeElement(doc.Element),
                    SpellId = doc.SpellId,
                    DocumentedName = doc.DocumentedName,
                    ContractName = contract?.SpellName,
                    DocumentedRole = doc.DocumentedRole,
                    TacticalOrder = doc.TacticalOrder,
                    KnownByRegistry = contract != null,
                    PayloadOnly = payloadSpellIds.Contains(doc.SpellId),
                    BehaviorCritical = criticalSpellIds.Contains(doc.SpellId)
                };
                entry.Observations.AddRange(matchingObservations);
                Classify(entry);
                report.Entries.Add(entry);
            }

            FinalizeReport(report);
            return report;
        }

        public IReadOnlyList<RotationDocSpellEntry> ParseRotations(string rotationsDirectory = null)
        {
            var repositoryRoot = FindRepositoryRoot(AppDomain.CurrentDomain.BaseDirectory)
                ?? FindRepositoryRoot(Directory.GetCurrentDirectory())
                ?? Directory.GetCurrentDirectory();
            var reportsDirectory = Path.Combine(repositoryRoot, "Reports", "adventurer-ai");
            var directory = string.IsNullOrWhiteSpace(rotationsDirectory)
                ? Directory.Exists(reportsDirectory)
                    ? reportsDirectory
                    : Path.Combine(repositoryRoot, "Docs", "rotations")
                : rotationsDirectory;

            if (!Directory.Exists(directory))
                return new List<RotationDocSpellEntry>();

            return Directory.GetFiles(directory, "*.md")
                .SelectMany(ParseRotationFile)
                .ToList();
        }

        public static string Serialize(RotationCoverageReport report)
        {
            return JsonConvert.SerializeObject(report, Formatting.Indented, new JsonSerializerSettings
            {
                Converters = new List<JsonConverter> { new StringEnumConverter() },
                NullValueHandling = NullValueHandling.Ignore
            });
        }

        public static string RenderMarkdown(RotationCoverageReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Adventurer Rotation Coverage");
            sb.AppendLine();
            sb.AppendLine("- Status: `" + report.Status + "`");
            sb.AppendLine("- Mode: `" + report.Mode + "`");
            sb.AppendLine("- Breeds: `" + report.BreedCount + "`");
            sb.AppendLine("- Entries: `" + report.EntryCount + "`");
            sb.AppendLine("- Blocking issues: `" + report.BlockingIssueCount + "`");
            sb.AppendLine("- Observed useful: `" + report.ObservedUsefulCount + "`");
            sb.AppendLine("- Observed NoEffect: `" + report.ObservedNoEffectCount + "`");
            sb.AppendLine("- Needs scenario: `" + report.NeedsScenarioCount + "`");
            sb.AppendLine("- Payload only: `" + report.PayloadOnlyCount + "`");
            sb.AppendLine();

            if (report.BlockingIssues.Count > 0)
            {
                sb.AppendLine("## Blocking Issues");
                sb.AppendLine();
                foreach (var issue in report.BlockingIssues.Take(100))
                    sb.AppendLine("- " + issue);
                sb.AppendLine();
            }

            foreach (var breedGroup in report.Entries.GroupBy(entry => entry.Breed).OrderBy(group => group.Key.ToString()))
            {
                sb.AppendLine("## " + breedGroup.Key);
                sb.AppendLine();
                sb.AppendLine("| Spell | Element | Role | Status | Reasons |");
                sb.AppendLine("| ---: | --- | --- | --- | --- |");
                foreach (var entry in breedGroup.OrderBy(entry => entry.Element).ThenBy(entry => entry.TacticalOrder).ThenBy(entry => entry.SpellId))
                {
                    sb.AppendLine(string.Format(
                        "| {0} `{1}` | {2} | {3} | `{4}` | {5} |",
                        entry.SpellId,
                        EscapeMarkdown(entry.DocumentedName ?? entry.ContractName ?? "?"),
                        EscapeMarkdown(entry.Element),
                        EscapeMarkdown(entry.DocumentedRole),
                        entry.Status,
                        EscapeMarkdown(string.Join("; ", entry.Reasons))));
                }
                sb.AppendLine();
            }

            return sb.ToString();
        }

        private static IEnumerable<RotationDocSpellEntry> ParseRotationFile(string path)
        {
            PlayableBreedEnum breed;
            string fileElement;
            if (!TryParseBreedAndElement(path, out breed, out fileElement))
                yield break;

            var currentElement = string.IsNullOrWhiteSpace(fileElement) ? "General" : fileElement;
            var currentSection = "Rotation";
            var tacticalOrder = 0;
            var seenTableIds = new HashSet<string>();

            foreach (var line in File.ReadLines(path))
            {
                if (line.TrimStart().StartsWith("## ", StringComparison.Ordinal))
                    currentSection = Clean(line.TrimStart().Substring(3));

                var header = HeaderRegex.Match(line);
                if (header.Success)
                {
                    currentElement = NormalizeElement(header.Groups[1].Value);
                    tacticalOrder = 0;
                    continue;
                }

                var table = TryParseTableLine(line, breed, path, currentElement);
                if (table != null)
                {
                    seenTableIds.Add(breed + ":" + table.SpellId + ":" + NormalizeElement(table.Element));
                    yield return table;
                    continue;
                }

                var reportTable = TryParseReportTableLine(line, breed, path, currentElement, currentSection, ref tacticalOrder);
                if (reportTable != null)
                {
                    var reportKey = breed + ":" + reportTable.SpellId + ":" + NormalizeElement(reportTable.Element);
                    if (!seenTableIds.Contains(reportKey))
                    {
                        seenTableIds.Add(reportKey);
                        yield return reportTable;
                    }
                    continue;
                }

                foreach (var listEntry in TryParseElementSpellListLine(line, breed, path))
                {
                    seenTableIds.Add(breed + ":" + listEntry.SpellId + ":" + NormalizeElement(listEntry.Element));
                    yield return listEntry;
                }

                var numbered = NumberedSpellRegex.Match(line);
                if (!numbered.Success)
                    continue;

                int spellId;
                if (!int.TryParse(numbered.Groups[2].Value, out spellId))
                    continue;

                tacticalOrder++;
                var key = breed + ":" + spellId + ":" + NormalizeElement(currentElement);
                if (seenTableIds.Contains(key))
                    continue;

                yield return new RotationDocSpellEntry
                {
                    Breed = breed,
                    SourcePath = path,
                    Element = currentElement,
                    SpellId = spellId,
                    DocumentedName = Clean(numbered.Groups[1].Value),
                    DocumentedRole = "Rotation",
                    TacticalOrder = tacticalOrder,
                    SourceKind = "numbered-rotation"
                };
            }
        }

        private static bool TryParseBreedAndElement(string path, out PlayableBreedEnum breed, out string element)
        {
            breed = default(PlayableBreedEnum);
            element = null;

            var fileName = Path.GetFileNameWithoutExtension(path);
            if (Enum.TryParse(fileName, true, out breed))
                return true;

            var split = fileName.Split(new[] { '-' }, 2);
            if (split.Length == 2 && Enum.TryParse(split[0], true, out breed))
            {
                element = NormalizeElement(split[1]);
                return true;
            }

            return false;
        }

        private static IEnumerable<RotationDocSpellEntry> TryParseElementSpellListLine(
            string line,
            PlayableBreedEnum breed,
            string path)
        {
            if (string.IsNullOrWhiteSpace(line) || !line.TrimStart().StartsWith("|"))
                yield break;

            var split = line.Split('|')
                .Select(Clean)
                .ToList();
            if (split.Count < 4)
                yield break;

            var cells = split
                .Skip(1)
                .Take(split.Count - 2)
                .ToArray();
            if (cells.Length < 2
                || string.IsNullOrWhiteSpace(cells[0])
                || cells[0].Equals("Element", StringComparison.OrdinalIgnoreCase)
                || cells[0].StartsWith("---", StringComparison.Ordinal))
                yield break;

            var order = 0;
            foreach (Match match in InlineSpellRegex.Matches(cells[1]))
            {
                int spellId;
                if (!int.TryParse(match.Groups["id"].Value, out spellId))
                    continue;

                order++;
                yield return new RotationDocSpellEntry
                {
                    Breed = breed,
                    SourcePath = path,
                    Element = NormalizeElement(cells[0]),
                    SpellId = spellId,
                    DocumentedName = Clean(match.Groups["name"].Value),
                    DocumentedRole = cells[0],
                    TacticalOrder = order,
                    SourceKind = "element-spell-list"
                };
            }
        }

        private static RotationDocSpellEntry TryParseTableLine(string line, PlayableBreedEnum breed, string path, string currentElement)
        {
            if (string.IsNullOrWhiteSpace(line) || !line.TrimStart().StartsWith("|"))
                return null;

            var split = line.Split('|')
                .Select(Clean)
                .ToList();
            if (split.Count < 4)
                return null;

            var cells = split
                .Skip(1)
                .Take(split.Count - 2)
                .ToArray();
            if (cells.Length < 5)
                return null;

            int spellId;
            if (!int.TryParse(cells[0], out spellId))
                return null;

            return new RotationDocSpellEntry
            {
                Breed = breed,
                SourcePath = path,
                Element = cells.Length > 4 && !string.IsNullOrWhiteSpace(cells[4]) && cells[4] != "-"
                    ? cells[4]
                    : currentElement,
                SpellId = spellId,
                DocumentedName = cells.Length > 1 ? cells[1] : null,
                DocumentedRole = cells.Length > 3 ? cells[3] : null,
                SourceKind = "spell-table"
            };
        }

        private static RotationDocSpellEntry TryParseReportTableLine(
            string line,
            PlayableBreedEnum breed,
            string path,
            string currentElement,
            string currentSection,
            ref int tacticalOrder)
        {
            if (string.IsNullOrWhiteSpace(line) || !line.TrimStart().StartsWith("|"))
                return null;

            var split = line.Split('|')
                .Select(Clean)
                .ToList();
            if (split.Count < 4)
                return null;

            var cells = split
                .Skip(1)
                .Take(split.Count - 2)
                .ToArray();
            if (cells.Length < 1
                || string.IsNullOrWhiteSpace(cells[0])
                || cells[0].Equals("Spell", StringComparison.OrdinalIgnoreCase)
                || cells[0].StartsWith("---", StringComparison.Ordinal))
            {
                return null;
            }

            var match = ReportSpellCellRegex.Match(cells[0]);
            if (!match.Success)
                return null;

            int spellId;
            if (!int.TryParse(match.Groups["id"].Value, out spellId))
                return null;

            tacticalOrder++;
            return new RotationDocSpellEntry
            {
                Breed = breed,
                SourcePath = path,
                Element = currentElement,
                SpellId = spellId,
                DocumentedName = Clean(match.Groups["name"].Value),
                DocumentedRole = currentSection,
                TacticalOrder = tacticalOrder,
                SourceKind = "adventurer-ai-report"
            };
        }

        private static HashSet<int> BuildPayloadSpellIdSet(IEnumerable<SpellUnderstanding> understandings)
        {
            return new HashSet<int>((understandings ?? Enumerable.Empty<SpellUnderstanding>())
                .SelectMany(spell => spell.Levels)
                .SelectMany(level => level.Effects)
                .SelectMany(effect => effect.SubSpells)
                .Where(sub => sub.SpellId > 0)
                .Select(sub => sub.SpellId));
        }

        private static void Classify(RotationCoverageEntry entry)
        {
            if (!entry.KnownByRegistry)
            {
                entry.Status = RotationCoverageStatus.DocUnknownSpell;
                entry.Blocking = true;
                entry.Reasons.Add("spell id is documented but absent from adventurer registry");
                return;
            }

            if (entry.Observations.Any(obs => obs.NoEffect || obs.FailedCast))
            {
                entry.Status = RotationCoverageStatus.ObservedNoEffect;
                entry.Blocking = true;
                entry.Reasons.Add("runtime trace observed NoEffect or failed cast");
                return;
            }

            if (entry.Observations.Any(obs => obs.Useful))
            {
                entry.Status = RotationCoverageStatus.ObservedUseful;
                entry.Reasons.Add("runtime trace observed useful outcome");
                return;
            }

            if (entry.PayloadOnly)
            {
                entry.Status = RotationCoverageStatus.PayloadOnly;
                entry.Reasons.Add("spell appears only as a sub-spell payload");
                return;
            }

            if (entry.Observations.Any(obs => obs.LegalPositiveButNotChosen))
            {
                entry.Status = RotationCoverageStatus.LegalButNeverChosen;
                entry.Reasons.Add("legal positive action was present but not selected in trace");
                return;
            }

            entry.Status = RotationCoverageStatus.NeedsScenario;
            entry.Reasons.Add(entry.BehaviorCritical
                ? "behavior-critical spell needs a targeted runtime scenario"
                : "audit-first mode does not require runtime proof yet");
        }

        private static void FinalizeReport(RotationCoverageReport report)
        {
            report.EntryCount = report.Entries.Count;
            report.BlockingIssueCount = report.Entries.Count(entry => entry.Blocking);
            report.ObservedUsefulCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.ObservedUseful);
            report.ObservedNoEffectCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.ObservedNoEffect);
            report.NeedsScenarioCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.NeedsScenario);
            report.PayloadOnlyCount = report.Entries.Count(entry => entry.Status == RotationCoverageStatus.PayloadOnly);
            report.Status = report.BlockingIssueCount == 0 ? "pass" : "fail";
            report.BlockingIssues.AddRange(report.Entries
                .Where(entry => entry.Blocking)
                .Select(entry => string.Format(
                    "{0} {1} `{2}`: {3}",
                    entry.Breed,
                    entry.SpellId,
                    entry.DocumentedName ?? entry.ContractName ?? "?",
                    string.Join("; ", entry.Reasons))));
        }

        private static string NormalizeElement(string value)
        {
            value = Clean(value);
            if (string.IsNullOrWhiteSpace(value) || value == "-")
                return "General";

            var lower = value.ToLowerInvariant();
            if (lower.Contains("feu") || lower.Contains("fire"))
                return "Fire";
            if (lower.Contains("eau") || lower.Contains("water"))
                return "Water";
            if (lower.Contains("terre") || lower.Contains("earth"))
                return "Earth";
            if (lower.Contains("air"))
                return "Air";
            if (lower.Contains("neutre") || lower.Contains("neutral"))
                return "Neutral";

            switch (lower)
            {
                case "feu":
                case "fire":
                    return "Fire";
                case "eau":
                case "water":
                    return "Water";
                case "terre":
                case "earth":
                    return "Earth";
                case "air":
                    return "Air";
                case "neutre":
                case "neutral":
                    return "Neutral";
                default:
                    return value;
            }
        }

        private static string Clean(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : value.Trim().Trim('*', '`').Trim();
        }

        private static string EscapeMarkdown(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "" : value.Replace("|", "\\|");
        }

        private static string FindRepositoryRoot(string startDirectory)
        {
            var directory = new DirectoryInfo(startDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "server"))
                    && Directory.Exists(Path.Combine(directory.FullName, "Docs")))
                    return directory.FullName;

                directory = directory.Parent;
            }

            return null;
        }
    }
}

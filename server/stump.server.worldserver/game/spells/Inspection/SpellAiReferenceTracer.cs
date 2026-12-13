using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    public static class SpellAiReferenceTracer
    {
        public static List<SpellAiReference> FindReferences(int spellId)
        {
            var root = FindRepositoryRoot();
            if (root == null)
                return new List<SpellAiReference>();

            var references = new List<SpellAiReference>();
            foreach (var source in GetReferenceSources(root))
                AddReferences(source, spellId, references);

            return references
                .GroupBy(reference => reference.BreedName + "|" + reference.ArrayName)
                .Select(group => group.First())
                .OrderBy(reference => reference.BreedName)
                .ThenBy(reference => reference.ArrayName)
                .ToList();
        }

        private static string FindRepositoryRoot()
        {
            foreach (var start in GetSearchStarts())
            {
                var current = start;
                while (!string.IsNullOrWhiteSpace(current))
                {
                    if (Directory.Exists(Path.Combine(current, "server", "stump.server.worldserver"))
                        && Directory.Exists(Path.Combine(current, "Docs")))
                        return current;

                    current = Directory.GetParent(current)?.FullName;
                }
            }

            return null;
        }

        private static IEnumerable<string> GetSearchStarts()
        {
            yield return Directory.GetCurrentDirectory();
            yield return AppDomain.CurrentDomain.BaseDirectory;
        }

        private static IEnumerable<ReferenceSource> GetReferenceSources(string root)
        {
            var adventurerRoot = Path.Combine(root, "server", "stump.server.worldserver", "AI", "Fights", "Brain", "Custom", "Adventurers");
            var mechanicsRoot = Path.Combine(adventurerRoot, "Mechanics");
            var rotationsRoot = Path.Combine(adventurerRoot, "Rotations");
            var docsRoot = Path.Combine(root, "Docs", "rotations");

            foreach (var file in EnumerateFiles(mechanicsRoot, "*.cs"))
                yield return new ReferenceSource(file, GetBreedName(file), "advisor");

            foreach (var file in EnumerateFiles(rotationsRoot, "*.cs"))
                yield return new ReferenceSource(file, GetBreedName(file), "rotation");

            foreach (var file in EnumerateFiles(docsRoot, "*.md"))
                yield return new ReferenceSource(file, Path.GetFileNameWithoutExtension(file), "rotation-doc");

            yield return new ReferenceSource(Path.Combine(adventurerRoot, "AdventurerPlanner.cs"), "Planner", "planner");
            yield return new ReferenceSource(Path.Combine(adventurerRoot, "AdventurerActions.cs"), "SharedActions", "shared-actions");
            yield return new ReferenceSource(Path.Combine(adventurerRoot, "SpecialSpellRuleRegistry.cs"), "SpecialRules", "special-rule");
            yield return new ReferenceSource(Path.Combine(adventurerRoot, "SpecialSpellRuleContractBridge.cs"), "SpecialRules", "special-rule");
        }

        private static IEnumerable<string> EnumerateFiles(string directory, string pattern)
        {
            if (!Directory.Exists(directory))
                return Enumerable.Empty<string>();

            return Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly);
        }

        private static void AddReferences(ReferenceSource source, int spellId, List<SpellAiReference> references)
        {
            if (!File.Exists(source.Path))
                return;

            var spellPattern = new Regex("(?<!\\d)" + Regex.Escape(spellId.ToString()) + "(?!\\d)");
            var lines = File.ReadAllLines(source.Path);
            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                if (!spellPattern.IsMatch(lines[lineIndex]))
                    continue;

                references.Add(new SpellAiReference
                {
                    BreedName = source.BreedName,
                    ArrayName = source.Kind + ":" + ToDisplayPath(source.Path) + ":" + (lineIndex + 1),
                    Index = references.Count(reference => reference.BreedName == source.BreedName)
                });
            }
        }

        private static string GetBreedName(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            foreach (var suffix in new[]
            {
                "Advisor",
                "RotationBook",
                "MechanicRegistry",
                "ElementPriorityRegistry",
                "Beacon",
                "Glyph",
                "Trap",
                "Bomb",
                "Turret",
                "Rune",
                "Prey"
            })
            {
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - suffix.Length);
            }

            return string.IsNullOrWhiteSpace(name) ? "Adventurer" : name;
        }

        private static string ToDisplayPath(string path)
        {
            return path.Replace('\\', '/');
        }

        private sealed class ReferenceSource
        {
            public ReferenceSource(string path, string breedName, string kind)
            {
                Path = path;
                BreedName = breedName;
                Kind = kind;
            }

            public string Path { get; }
            public string BreedName { get; }
            public string Kind { get; }
        }
    }
}

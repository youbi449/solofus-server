using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    public static class AdventurerInspectionCli
    {
        public static string RenderInspectJson(string breedArg)
        {
            var breed = ResolveBreed(breedArg);
            var breedRecord = BreedManager.Instance.GetBreed(breed);

            var spellIds = new SortedSet<int>();
            if (breedRecord != null && breedRecord.Spells != null)
            {
                foreach (var breedSpell in breedRecord.Spells)
                {
                    if (breedSpell.Spell > 0)
                        spellIds.Add(breedSpell.Spell);
                    if (breedSpell.VariantId > 0)
                        spellIds.Add(breedSpell.VariantId);
                }
            }

            var spells = spellIds
                .Select(BuildAdventurerSpellInspection)
                .Where(s => s != null)
                .ToList();

            var model = new
            {
                breedId = (int)breed,
                breedName = breed.ToString(),
                brainClass = (string)null,
                implemented = false,
                combatAiEnabled = false,
                spells,
                mechanicsHints = BuildMechanicsHints(breed, spells),
                missingRisks = BuildMissingRisks(breed, spells)
            };

            return JsonConvert.SerializeObject(model, Formatting.Indented);
        }

        public static string RenderAnalyzeJson(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Missing run JSON path.");
            if (!File.Exists(path))
                throw new FileNotFoundException("Run JSON file not found.", path);

            var root = JObject.Parse(File.ReadAllText(path));
            var events = root.SelectTokens("$..events[*]").Concat(root.SelectTokens("$..combatEvents[*]")).ToList();
            var turns = root.SelectTokens("$..turns[*]").ToList();
            var failedCasts = events.Count(e => EventName(e).Contains("failed"));
            var successfulCasts = events.Count(e => EventName(e).Contains("casted") || EventName(e).Contains("cast_success"));
            var hpChanges = events.Count(e => EventName(e).Contains("hp_changed"));

            var findings = new List<string>();
            if (turns.Count == 0)
                findings.Add("No adventurer turns found in run JSON.");
            if (successfulCasts == 0)
                findings.Add("No successful spell casts found.");
            if (failedCasts > 0)
                findings.Add(failedCasts + " failed spell cast event(s) found.");
            if (hpChanges == 0)
                findings.Add("No HP change event found; damage/heal impact was not observed.");

            var verdict = successfulCasts == 0 || turns.Count == 0 ? "fail" : (failedCasts > 0 || hpChanges == 0 ? "warn" : "pass");
            var model = new
            {
                status = "analyzed",
                verdict,
                metrics = new
                {
                    turns = turns.Count,
                    successfulCasts,
                    failedCasts,
                    hpChanges
                },
                findings
            };

            return JsonConvert.SerializeObject(model, Formatting.Indented);
        }

        static string EventName(JToken token)
        {
            return (string)(token["event"] ?? token["Event"]) ?? string.Empty;
        }

        static object BuildAdventurerSpellInspection(int spellId)
        {
            var template = SpellManager.Instance.GetSpellTemplate(spellId);
            if (template == null)
                return null;

            var inspection = SpellInspectionBuilder.Build(template);
            var maxLevel = Math.Max(1, inspection.Levels.Count);
            var semantic = new Spell(template, (byte)maxLevel).Semantic;

            return new
            {
                spellId = spellId,
                name = template.Name,
                role = GuessAiRole(semantic, inspection.TacticalSummary),
                capabilities = semantic.Capabilities.ToString(),
                targetTypes = semantic.TargetTypes.ToString(),
                primaryElement = semantic.PrimaryElement.HasValue ? semantic.PrimaryElement.Value.ToString() : null,
                averageDamage = semantic.TotalAverageDamage,
                averageHeal = semantic.TotalAverageHeal,
                inspection
            };
        }

        static string GuessAiRole(SpellSemantic semantic, string tacticalSummary)
        {
            if (semantic.IsSummon) return "summon";
            if (semantic.IsHeal) return "heal";
            if (semantic.IsBuff) return "buff";
            if (semantic.IsMovement) return "movement";
            if (semantic.IsControl) return "control";
            if (semantic.IsAttack) return "damage";
            return string.IsNullOrWhiteSpace(tacticalSummary) ? "utility" : tacticalSummary;
        }

        static IReadOnlyList<string> BuildMechanicsHints(PlayableBreedEnum breed, IReadOnlyList<object> spells)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Xelor:
                    return new[] { "Validate Telefrag setup with summons/pivots before direct damage.", "Check SymetricTeleport handlers for placement spells." };
                case PlayableBreedEnum.Osamodas:
                    return new[] { "Validate summon placement, then buff own summons instead of enemies." };
                case PlayableBreedEnum.Roublard:
                    return new[] { "Validate bomb placement before detonation or displacement spells." };
                case PlayableBreedEnum.Sadida:
                    return new[] { "Validate doll summon roles and only buff/control when a doll exists." };
                case PlayableBreedEnum.Feca:
                    return new[] { "Validate glyph/shield value; do not spend AP on empty utility casts." };
                default:
                    return new[] { "Audit every utility spell for explicit tactical value before adding brain branches." };
            }
        }

        static IReadOnlyList<string> BuildMissingRisks(PlayableBreedEnum breed, IReadOnlyList<object> spells)
        {
            var risks = new List<string>();
            risks.Add("Adventurer combat AI is currently disabled; automatic turns are skipped.");
            if (spells.Count == 0)
                risks.Add("No breed spells were resolved from BreedManager.");
            if (breed == PlayableBreedEnum.Sacrieur || breed == PlayableBreedEnum.Ouginak)
                risks.Add("Melee-first breed: current ranged/default helper patterns may be unsafe.");
            return risks;
        }

        static PlayableBreedEnum ResolveBreed(string arg)
        {
            if (string.IsNullOrWhiteSpace(arg))
                throw new ArgumentException("Missing breed. Use a breed id or PlayableBreedEnum name.");

            int id;
            if (int.TryParse(arg, out id) && Enum.IsDefined(typeof(PlayableBreedEnum), id))
                return (PlayableBreedEnum)id;

            PlayableBreedEnum breed;
            if (Enum.TryParse(arg, true, out breed))
                return breed;

            throw new ArgumentException("Unknown breed: " + arg);
        }
    }
}

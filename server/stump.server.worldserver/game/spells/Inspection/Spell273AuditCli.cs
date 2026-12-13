using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    public static class Spell273AuditCli
    {
        static readonly EffectsEnum[] SummonEffects =
        {
            EffectsEnum.Effect_Summon,
            EffectsEnum.Effect_SummonSlave,
            EffectsEnum.Effect_KillAndSummon,
            EffectsEnum.Effect_KillAndSummon_2796
        };

        static readonly EffectsEnum[] SubSpellEffects =
        {
            EffectsEnum.Effect_CastSpell_1160,
            EffectsEnum.Effect_CastSpell_1017,
            EffectsEnum.Effect_CastSpell_2160,
            EffectsEnum.Effect_CastSpell_1175,
            EffectsEnum.Effect_2792,
            EffectsEnum.Effect_2794,
            EffectsEnum.Effect_1018
        };

        public static string RenderJson(string idsFile, string dumpFile)
        {
            var idFilter = LoadIds(idsFile);
            var dump = string.IsNullOrWhiteSpace(dumpFile)
                ? null
                : new StreamWriter(dumpFile);

            var missingTemplate = new Dictionary<int, int>();
            var missingMonster = new Dictionary<string, int>();
            var missingSubspell = new Dictionary<int, int>();
            var priorityCrash = new Dictionary<int, int>();
            var noopAction = new Dictionary<int, int>();
            var emptyLevels = 0;
            var spells = 0;
            var levels = 0;
            var effects = 0;
            var okSpells = 0;

            try
            {
                foreach (var template in SpellManager.Instance.GetSpellTemplates().OrderBy(x => x.Id))
                {
                    if (idFilter != null && !idFilter.Contains(template.Id))
                        continue;

                    spells++;
                    var spellHasIssue = false;
                    IEnumerable<Stump.Server.WorldServer.Database.Spells.SpellLevelTemplate> spellLevels;
                    try
                    {
                        spellLevels = SpellManager.Instance.GetSpellLevels(template).ToArray();
                    }
                    catch
                    {
                        emptyLevels++;
                        spellHasIssue = true;
                        continue;
                    }

                    foreach (var level in spellLevels)
                    {
                        levels++;
                        var levelEffects = (level.Effects ?? Enumerable.Empty<EffectDice>())
                            .Concat(level.CriticalEffects ?? Enumerable.Empty<EffectDice>());
                        var count = 0;
                        foreach (var effect in levelEffects)
                        {
                            count++;
                            effects++;
                            AuditEffect(template.Id, level.Id, effect, dump,
                                missingTemplate, missingMonster, missingSubspell, priorityCrash, noopAction,
                                ref spellHasIssue);
                        }

                        if (count == 0)
                            emptyLevels++;
                    }

                    if (!spellHasIssue)
                        okSpells++;
                }
            }
            finally
            {
                if (dump != null)
                    dump.Dispose();
            }

            var report = new
            {
                spells,
                okSpells,
                levels,
                effects,
                emptyLevels,
                missingTemplate = Top(missingTemplate, 40),
                missingMonster = Top(missingMonster, 40),
                missingSubspell = Top(missingSubspell, 40),
                priorityCrash = Top(priorityCrash, 40),
                noopAction = Top(noopAction, 40),
                missingTemplateCount = missingTemplate.Count,
                missingMonsterCount = missingMonster.Count,
                missingSubspellCount = missingSubspell.Count,
                priorityCrashCount = priorityCrash.Count,
                noopActionCount = noopAction.Count,
                dumpFile,
                fail = missingTemplate.Count
                    + missingMonster.Count
                    + priorityCrash.Count
                    + noopAction.Count
            };

            return JsonConvert.SerializeObject(report, Formatting.Indented);
        }

        static void AuditEffect(
            int spellId,
            uint levelId,
            EffectDice effect,
            TextWriter dump,
            Dictionary<int, int> missingTemplate,
            Dictionary<string, int> missingMonster,
            Dictionary<int, int> missingSubspell,
            Dictionary<int, int> priorityCrash,
            Dictionary<int, int> noopAction,
            ref bool spellHasIssue)
        {
            var effectId = (int)effect.EffectId;
            if (dump != null)
            {
                dump.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}",
                    spellId,
                    levelId,
                    effectId,
                    effect.DiceNum,
                    effect.DiceFace,
                    effect.Value,
                    effect.Duration,
                    effect.ZoneShape,
                    (effect.TargetMask ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ')));
            }

            var template = effect.Template;
            if (template == null)
            {
                Bump(missingTemplate, effectId);
                spellHasIssue = true;
            }

            try
            {
                var ignored = effect.Priority;
            }
            catch
            {
                Bump(priorityCrash, effectId);
                spellHasIssue = true;
            }

            var handlerName = EffectManager.Instance.GetSpellEffectHandlerTypeName(effect.EffectId);
            var isDefault = handlerName == typeof(DefaultSpellEffect).Name;
            if (isDefault && template != null && template.UseInFight && template.Active)
            {
                Bump(noopAction, effectId);
                spellHasIssue = true;
            }

            if (SummonEffects.Contains(effect.EffectId))
            {
                var grade = effect.DiceFace > 0 ? effect.DiceFace : 1;
                if (MonsterManager.Instance.GetMonsterGrade(effect.DiceNum, grade) == null)
                {
                    Bump(missingMonster, effect.DiceNum + ":" + grade);
                    spellHasIssue = true;
                }
            }

            if (SubSpellEffects.Contains(effect.EffectId) && effect.DiceNum > 0)
            {
                if (SpellManager.Instance.GetSpellTemplate(effect.DiceNum) == null)
                    Bump(missingSubspell, effect.DiceNum);
            }
        }

        static HashSet<int> LoadIds(string idsFile)
        {
            if (string.IsNullOrWhiteSpace(idsFile) || !File.Exists(idsFile))
                return null;

            var ids = new HashSet<int>();
            foreach (var line in File.ReadAllLines(idsFile))
            {
                int id;
                if (int.TryParse(line.Trim(), out id))
                    ids.Add(id);
            }

            return ids.Count == 0 ? null : ids;
        }

        static void Bump<T>(Dictionary<T, int> map, T key)
        {
            int n;
            map.TryGetValue(key, out n);
            map[key] = n + 1;
        }

        static object Top<T>(Dictionary<T, int> map, int take)
        {
            return map.OrderByDescending(x => x.Value).Take(take)
                .Select(x => new { id = x.Key.ToString(), count = x.Value })
                .ToArray();
        }
    }
}

#region License GNU GPL
// SpellsCommands.cs
// 
// Copyright (C) 2013 - BehaviorIsManaged
// 
// This program is free software; you can redistribute it and/or modify it 
// under the terms of the GNU General Public License as published by the Free Software Foundation;
// either version 2 of the License, or (at your option) any later version.
// 
// This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; 
// without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. 
// See the GNU General Public License for more details. 
// You should have received a copy of the GNU General Public License along with this program; 
// if not, write to the Free Software Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
#endregion

using System;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Inspection;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class SpellsCommands : SubCommandContainer
    {
        public SpellsCommands()
        {
            Aliases = new[] { "spell" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            Description = "Manage spells";
        }
    }

    public class LearnSpellCommand : TargetSubCommand
    {
        public LearnSpellCommand()
        {
            Aliases = new[] { "learn", "add" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Learn the given spell";
            AddParameter("spell", "spell", "Given spell to learn", converter: ParametersConverter.SpellTemplateConverter);
            AddTargetParameter(true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var spell = trigger.Get<SpellTemplate>("spell");

            var target = GetTarget(trigger);

            var result = target.Spells.LearnSpell(spell);

            if (result != null)
                trigger.Reply("'{0}' learned the spell '{1}'", trigger.Bold(target), trigger.Bold(spell.Name));
            else
                trigger.ReplyError("Spell {0} not learned. Unknow reason", trigger.Bold(spell.Name));

            Handlers.Inventory.InventoryHandler.SendSpellListMessage(target.Client, true);
        }
    }

    public class UnLearnSpellCommand : TargetSubCommand
    {
        public UnLearnSpellCommand()
        {
            Aliases = new[] { "unlearn", "forget", "remove" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Forget the given spell";
            AddParameter("spell", "spell", "Given spell to forget", converter: ParametersConverter.SpellTemplateConverter);
            AddTargetParameter(true);
            AddParameter<bool>("keep", "keep", "If true, keep the spell but reset it to level 1", isOptional: true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var spell = trigger.Get<SpellTemplate>("spell");
            var target = GetTarget(trigger);

            var result = trigger.Get<bool>("keep") ? target.Spells.ForgetSpell(spell) : target.Spells.UnLearnSpell(spell);

            if (result)
                trigger.Reply("'{0}' forgot the spell '{1}'{2}", trigger.Bold(target), trigger.Bold(spell.Name),
                    trigger.Get<bool>("keep") ? " (but kept it)" : string.Empty);
            else
                trigger.ReplyError("Spell {0} not unlearned. {1} may not have this spell", trigger.Bold(spell.Name), trigger.Bold(target));

        }
    }

    public class LearnMonsterSpellCommand : TargetSubCommand
    {
        public LearnMonsterSpellCommand()
        {
            Aliases = new[] { "learnmonster" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Learn the given spell";
            AddParameter("monster", "monster", "Target monster to learn spells", converter: ParametersConverter.MonsterTemplateConverter, isOptional: true);
            AddTargetParameter(true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var monster = trigger.Get<MonsterTemplate>("monster");
            var target = GetTarget(trigger);

            foreach (var spell in monster.Grades.FirstOrDefault().SpellsTemplates)
            {
                var result = target.Spells.LearnSpell(spell.SpellId);

                if (result != null)
                    trigger.Reply("'{0}' learned the spell '{1}'", trigger.Bold(target), trigger.Bold(result.Template.Name));
                else
                    trigger.ReplyError("Spell {0} not learned. Unknow reason", trigger.Bold(spell.SpellId));
            }
        }
    }
    public class ListSpellsCommand : TargetSubCommand
    {
        public ListSpellsCommand()
        {
            Aliases = new[] { "list" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "List the spells of the target";
            AddTargetParameter(true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var target = GetTarget(trigger);
            foreach (var spell in target.Spells)
            {
                trigger.Reply("{0} ({1}) - Level {2}", trigger.Bold(spell.Template.Name), trigger.Bold(spell.Id),
                              trigger.Bold(spell.CurrentLevel));
            }
        }
    }

    public class SetSpellLevelCommand : TargetSubCommand
    {
        public SetSpellLevelCommand()
        {
            Aliases = new[] { "level" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Set the level of the given spell of the target";
            AddParameter("spell", "spell", "Given spell to forget", converter: ParametersConverter.SpellTemplateConverter);
            AddParameter<int>("level", "l");
            AddTargetParameter(true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var target = GetTarget(trigger);
            var template = trigger.Get<SpellTemplate>("spell");
            var level = trigger.Get<int>("level");

            var spell = target.Spells.GetSpell(template.Id);

            if (spell == null)
            {
                trigger.ReplyError("Spell {0} not found", trigger.Bold(spell));
                return;
            }

            if (!spell.ByLevel.ContainsKey(level))
            {
                trigger.ReplyError("Level {0} not found. Give a level between {1} and {2}", trigger.Bold(level),
                                   trigger.Bold(spell.ByLevel.Keys.Cast<int>().Min()), trigger.Bold(spell.ByLevel.Keys.Cast<int>().Max()));
                return;
            }

            spell.CurrentLevel = (byte)level;
            trigger.ReplyBold("{0}'s spell {1} is now level {2}", target, spell.Template.Name, level);
        }
    }

    public class SpellInfoCommand : SubCommand
    {
        public SpellInfoCommand()
        {
            Aliases = new[] { "info" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Get informations about a spell";
            AddParameter("spell", "spell", "Given spell to forget", converter: ParametersConverter.SpellTemplateConverter);
            AddParameter<int>("level", "l");
        }

        public override void Execute(TriggerBase trigger)
        {
            var template = trigger.Get<SpellTemplate>("spell");
            var level = trigger.Get<int>("level");

            ExploreSpell(template, level, false, trigger);
        }

        public static void ExploreSpell(SpellTemplate spell, int level, bool critical, TriggerBase trigger)
        {
            var levelTemplate = SpellManager.Instance.GetSpellLevel((int)spell.SpellLevelsIds[level - 1]);
            var type = SpellManager.Instance.GetSpellType(spell.TypeId);

            trigger.ReplyBold("Spell '{0}'  : {1} - Level {2}", spell.Id, spell.Name, level);
            trigger.ReplyBold("Type : {0} - {1}", type.ShortName, type.LongName);
            trigger.ReplyBold("Level.SpellBreed = {0}, Level.HideEffects = {1}", levelTemplate.SpellBreed, levelTemplate.HideEffects);
            trigger.ReplyBold("");

            foreach (var effect in critical ? levelTemplate.CriticalEffects : levelTemplate.Effects)
            {
                trigger.ReplyBold("Effect \"{0}\" ({1}, {2})", TextManager.Instance.GetText(effect.Template.DescriptionId), effect.EffectId, (int)effect.EffectId);
                trigger.ReplyBold("DiceFace = {0}, DiceNum = {1}, Value = {2}", effect.DiceFace, effect.DiceNum, effect.Value);
                trigger.ReplyBold("Hidden = {0}, Modificator = {1}, Random = {2}, Trigger = {3}, Delay = {4}", effect.Hidden, effect.Modificator, effect.Random, effect.Trigger, effect.Delay);
                trigger.ReplyBold("ZoneShape = {0}, ZoneSize = {1}-{2}, Duration = {3}, Target = {4}, Group = {5}", effect.ZoneShape, effect.ZoneMinSize, effect.ZoneSize, effect.Duration, effect.Targets, effect.Group);
                trigger.ReplyBold("Template.Active = {0}, Template.BonusType = {1}, Template.Boost = {2}", effect.Template.Active, effect.Template.BonusType, effect.Template.Boost);
                trigger.ReplyBold("Template.Category = {0}, Template.Characteristic = {1}, Template.ForceMinMax = {2}", effect.Template.Category, effect.Template.Characteristic, effect.Template.ForceMinMax);
                trigger.ReplyBold("Template.Operator = {0}, Template.Id = {1}, Template.ShowInSet = {2}", effect.Template.Operator, effect.Template.Id, effect.Template.ShowInSet);
                trigger.ReplyBold("Template.ShowInTooltip = {0}, Template.UseDice = {1}", effect.Template.ShowInTooltip, effect.Template.UseDice);
                trigger.ReplyBold("");
            }

            trigger.ReplyBold("");
            trigger.ReplyBold("---------------------------------------------");
            trigger.ReplyBold("");
        }
    }

    /// <summary>
    /// "spell inspect &lt;id&gt; [json]" — canonical server-side spell inspector.
    ///
    /// Shows spell identity, per-level cast constraints, effects, critical effects,
    /// cast-handler hints, advisory tactical role, and adventurer AI references.
    ///
    /// Use this command to verify what a spell does before changing AI or gameplay logic.
    /// </summary>
    public class SpellInspectCommand : SubCommand
    {
        public SpellInspectCommand()
        {
            Aliases = new[] { "inspect" };
            RequiredRole = RoleEnum.GameMaster_Padawan;
            ParentCommandType = typeof(SpellsCommands);
            Description = "Inspect canonical spell data (effects, constraints, cast handler, AI refs)";
            AddParameter<int>("spell", "spell", "Spell ID to inspect");
            AddParameter<bool>("json", "j", "Output machine-readable JSON instead of human-readable text",
                defaultValue: false, isOptional: true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var spellId = trigger.Get<int>("spell");
            var jsonMode = trigger.Get<bool>("json");

            var template = SpellManager.Instance.GetSpellTemplate(spellId);
            if (template == null)
            {
                trigger.ReplyError(
                    "Spell {0} not found. No spell template exists with this ID. " +
                    "Verify the ID against the spells_templates table or use 'spell list' on a character that knows the spell.",
                    trigger.Bold(spellId));
                return;
            }

            var model = SpellInspectionBuilder.Build(template);

            if (jsonMode)
                OutputJson(model, trigger);
            else
                OutputHuman(model, trigger);
        }

        // ── JSON output ───────────────────────────────────────────────────────────

        private static void OutputJson(SpellInspectionModel model, TriggerBase trigger)
        {
            var json = JsonConvert.SerializeObject(model, Formatting.Indented);
            // Split on newlines so each line is delivered as a separate reply line
            foreach (var line in json.Split(new[] { '\n' }, StringSplitOptions.None))
                trigger.Reply("{0}", line.TrimEnd('\r'));
        }

        // ── Human-readable output ─────────────────────────────────────────────────

        private static void OutputHuman(SpellInspectionModel model, TriggerBase trigger)
        {
            // Header
            trigger.ReplyBold("══════════════════════════════════════════");
            trigger.ReplyBold("Spell {0}: {1}", model.Id, model.Name);
            if (!string.IsNullOrEmpty(model.FrenchName) && model.FrenchName != model.Name)
                trigger.ReplyBold("Nom FR : {0}", model.FrenchName);
            if (!string.IsNullOrEmpty(model.FrenchDescription))
                trigger.ReplyBold("Description FR : {0}", model.FrenchDescription);
            if (!string.IsNullOrEmpty(model.TypeShortName))
                trigger.ReplyBold("Type : {0} / {1}", model.TypeShortName, model.TypeLongName);

            // Cast handler hint
            if (model.HasCustomCastHandler)
                trigger.ReplyBold("Handler : CUSTOM — {0}", model.CastHandlerTypeName);
            else
                trigger.ReplyBold("Handler : default cast path");

            // Advisory tactical role
            trigger.ReplyBold("Tactical (advisory) : {0}", model.TacticalSummary ?? "unknown");
            trigger.ReplyBold("══════════════════════════════════════════");

            // Per-level data
            foreach (var lvl in model.Levels)
            {
                trigger.ReplyBold("── Level {0} (row {1}) ──", lvl.LevelNumber, lvl.LevelRowId);
                trigger.ReplyBold(
                    "  AP:{0}  Range:{1}-{2}  LOS:{3}  Line:{4}  Diag:{5}  RangeBoostable:{6}",
                    lvl.ApCost, lvl.MinRange, lvl.Range,
                    lvl.CastTestLos ? "yes" : "no",
                    lvl.CastInLine ? "yes" : "no",
                    lvl.CastInDiagonal ? "yes" : "no",
                    lvl.RangeCanBeBoosted ? "yes" : "no");

                var castLimits = new StringBuilder();
                if (lvl.MaxCastPerTurn > 0) castLimits.Append($" MaxPerTurn:{lvl.MaxCastPerTurn}");
                if (lvl.MaxCastPerTarget > 0) castLimits.Append($" MaxPerTarget:{lvl.MaxCastPerTarget}");
                if (lvl.InitialCooldown > 0) castLimits.Append($" Cooldown:{lvl.InitialCooldown}");
                if (lvl.GlobalCooldown != 0) castLimits.Append($" GlobalCD:{lvl.GlobalCooldown}");
                if (lvl.MinPlayerLevel > 0) castLimits.Append($" MinLevel:{lvl.MinPlayerLevel}");
                if (lvl.CriticalHitProbability > 0) castLimits.Append($" Crit:{lvl.CriticalHitProbability}%");

                if (castLimits.Length > 0)
                    trigger.ReplyBold(" {0}", castLimits);

                // Effects
                if (lvl.Effects.Count > 0)
                {
                    trigger.ReplyBold("  Effects ({0}):", lvl.Effects.Count);
                    foreach (var e in lvl.Effects)
                        trigger.ReplyBold("    [{0}] {1} — {2}", e.EffectId, e.EffectName, FormatEffectRange(e));
                }

                // Critical effects (only show when different from normal effects)
                if (lvl.CriticalEffects.Count > 0)
                {
                    trigger.ReplyBold("  Critical Effects ({0}):", lvl.CriticalEffects.Count);
                    foreach (var e in lvl.CriticalEffects)
                        trigger.ReplyBold("    [{0}] {1} — {2}", e.EffectId, e.EffectName, FormatEffectRange(e));
                }
            }

            // AI references
            if (model.AiReferences.Count > 0)
            {
                trigger.ReplyBold("══════════════════════════════════════════");
                trigger.ReplyBold("AI References ({0}):", model.AiReferences.Count);
                foreach (var ref_ in model.AiReferences)
                    trigger.ReplyBold("  {0} > {1} [index {2}]", ref_.BreedName, ref_.ArrayName, ref_.Index);
            }
            else
            {
                trigger.ReplyBold("AI References : none");
            }

            trigger.ReplyBold("══════════════════════════════════════════");
        }

        private static string FormatEffectRange(EffectInspection e)
        {
            var sb = new StringBuilder();
            if (e.Min != e.Max && e.Min != 0)
                sb.Append($"{e.Min}-{e.Max}");
            else if (e.Max != 0)
                sb.Append(e.Max.ToString());
            else if (e.Value != 0)
                sb.Append(e.Value.ToString());
            else
                sb.Append("0");

            if (e.Duration != 0) sb.Append($" dur:{e.Duration}");
            if (e.Delay != 0) sb.Append($" delay:{e.Delay}");
            if (!string.IsNullOrEmpty(e.ZoneShape) && e.ZoneShape != "P" && e.ZoneShape != "None")
                sb.Append($" zone:{e.ZoneShape}/{e.ZoneSize}");
            return sb.ToString();
        }
    }

    public static class SpellInspectionCli
    {
        public static string RenderJson(int spellId)
        {
            var template = SpellManager.Instance.GetSpellTemplate(spellId);
            if (template == null)
                throw new InvalidOperationException(
                    string.Format("Spell {0} not found. No spell template exists with this ID.", spellId));

            var model = SpellInspectionBuilder.Build(template);
            return JsonConvert.SerializeObject(model, Formatting.Indented);
        }

        public static string RenderJson(int[] spellIds)
        {
            if (spellIds == null)
                throw new ArgumentNullException("spellIds");

            var models = spellIds.Select(spellId =>
            {
                var template = SpellManager.Instance.GetSpellTemplate(spellId);
                if (template == null)
                    throw new InvalidOperationException(
                        string.Format("Spell {0} not found. No spell template exists with this ID.", spellId));

                return SpellInspectionBuilder.Build(template);
            });

            return JsonConvert.SerializeObject(models, Formatting.Indented);
        }
    }

    public static class SpellSemanticCli
    {
        public static string RenderJson(int spellId)
        {
            var template = SpellManager.Instance.GetSpellTemplate(spellId);
            if (template == null)
                throw new InvalidOperationException(
                    string.Format("Spell {0} not found. No spell template exists with this ID.", spellId));

            var spell = new Spell(spellId, 1);
            var semantic = Stump.Server.WorldServer.Game.Spells.Semantics.SpellSemanticCache.Get(spell);

            var dump = new
            {
                spellId = semantic.SpellId,
                name = template.Name,
                level = semantic.SpellLevel,
                apCost = semantic.ApCost,
                range = new { min = semantic.MinRange, max = semantic.Range },
                cooldown = semantic.Cooldown,
                zone = semantic.ZoneSize > 0 ? new { size = semantic.ZoneSize, shape = semantic.ZoneShape.ToString() } : null,
                role = semantic.Role.ToString(),
                capabilities = semantic.Capabilities.ToString(),
                targets = new
                {
                    self = semantic.TargetsSelf,
                    allies = semantic.TargetsAllies,
                    enemies = semantic.TargetsEnemies,
                },
                damages = semantic.Damages.Select(d => new
                {
                    element = d.Element.ToString(),
                    min = d.Min,
                    max = d.Max,
                    average = d.AverageValue,
                    isPercent = d.IsPercent,
                    isSteal = d.IsSteal,
                    isPerHPLost = d.IsPerHPLost,
                    isPerAP = d.IsPerAP,
                    isRemainingMP = d.IsRemainingMP,
                }),
                heals = semantic.Heals.Select(h => new
                {
                    min = h.Min,
                    max = h.Max,
                    average = h.AverageValue,
                    isPercent = h.IsPercent,
                }),
                buffs = semantic.Buffs.Select(b => new
                {
                    type = b.Type.ToString(),
                    value = b.Value,
                    duration = b.Duration,
                    isPercent = b.IsPercent,
                }),
                debuffs = semantic.Debuffs.Select(d => new
                {
                    type = d.Type.ToString(),
                    value = d.Value,
                    duration = d.Duration,
                }),
                controls = semantic.Controls.Select(c => new
                {
                    type = c.Type.ToString(),
                    value = c.Value,
                    duration = c.Duration,
                }),
                movements = semantic.Movements.Select(m => new
                {
                    type = m.Type.ToString(),
                    distance = m.Distance,
                }),
                summons = semantic.Summons.Select(s => new
                {
                    type = s.Type.ToString(),
                    summonId = s.SummonId,
                    duration = s.Duration,
                }),
                specials = semantic.Specials.Select(s => new
                {
                    type = s.Type.ToString(),
                    triggerSpellId = s.TriggerSpellId,
                    duration = s.Duration,
                }),
                subSpells = semantic.SubSpells.Select(ss => new
                {
                    subSpellId = ss.SubSpellId,
                    level = ss.SubSpellLevel,
                    name = ss.Spell?.SpellId != null ? ss.Spell.SpellId.ToString() : "unknown",
                    damages = ss.Spell?.Damages?.Select(d => new
                    {
                        element = d.Element.ToString(),
                        min = d.Min,
                        max = d.Max,
                    }),
                    heals = ss.Spell?.Heals?.Select(h => new
                    {
                        min = h.Min,
                        max = h.Max,
                    }),
                }),
                totals = new
                {
                    averageDamage = semantic.TotalAverageDamage,
                    averageHeal = semantic.TotalAverageHeal,
                    hasSubSpellDamage = semantic.HasSubSpellDamage,
                    hasSubSpellHeal = semantic.HasSubSpellHeal,
                },
            };

            return JsonConvert.SerializeObject(dump, Formatting.Indented);
        }
    }
}

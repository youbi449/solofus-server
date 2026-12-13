using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Stump.Core.I18N;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    /// <summary>
    /// Assembles a <see cref="SpellInspectionModel"/> from canonical server-side spell data.
    /// Single entry point for all spell inspection paths (human-readable and JSON).
    /// </summary>
    public static class SpellInspectionBuilder
    {
        /// <summary>
        /// Build a full inspection model for the given spell template.
        /// Returns a model with all levels, effects, handler hints, tactical summary, and AI references.
        /// </summary>
        public static SpellInspectionModel Build(SpellTemplate template)
        {
            var model = new SpellInspectionModel
            {
                Id = template.Id,
                Name = template.Name,
                NameId = template.NameId,
                DescriptionId = template.DescriptionId,
                FrenchName = ResolveFrenchText(template.NameId),
                FrenchDescription = ResolveFrenchText(template.DescriptionId),
                TypeId = (int)template.TypeId,
                InspectionSource = "live-server",
            };

            var spellType = SpellManager.Instance.GetSpellType(template.TypeId);
            if (spellType != null)
            {
                model.TypeShortName = spellType.ShortName;
                model.TypeLongName = spellType.LongName;
            }

            model.HasCustomCastHandler = SpellManager.Instance.HasCustomCastHandler(template.Id);
            model.CastHandlerTypeName = SpellManager.Instance.GetCastHandlerTypeName(template.Id);

            int levelNum = 1;
            foreach (var levelTemplate in SpellManager.Instance.GetSpellLevels(template))
            {
                model.Levels.Add(BuildLevel(levelTemplate, levelNum));
                levelNum++;
            }

            model.TacticalSummary = SpellTacticalRoleClassifier.Classify(model);
            model.AiReferences = SpellAiReferenceTracer.FindReferences(template.Id);

            return model;
        }

        private static SpellLevelInspection BuildLevel(SpellLevelTemplate levelTemplate, int levelNum)
        {
            var level = new SpellLevelInspection
            {
                LevelNumber = levelNum,
                LevelRowId = levelTemplate.Id,
                ApCost = levelTemplate.ApCost,
                Range = levelTemplate.Range,
                MinRange = levelTemplate.MinRange,
                CastInLine = levelTemplate.CastInLine,
                CastInDiagonal = levelTemplate.CastInDiagonal,
                CastTestLos = levelTemplate.CastTestLos,
                RangeCanBeBoosted = levelTemplate.RangeCanBeBoosted,
                CriticalHitProbability = levelTemplate.CriticalHitProbability,
                CriticalFailureProbability = levelTemplate.CriticalFailureProbability,
                MaxCastPerTurn = levelTemplate.MaxCastPerTurn,
                MaxCastPerTarget = levelTemplate.MaxCastPerTarget,
                InitialCooldown = levelTemplate.InitialCooldown,
                GlobalCooldown = levelTemplate.GlobalCooldown,
                MinPlayerLevel = levelTemplate.MinPlayerLevel,
            };

            foreach (var effect in levelTemplate.Effects)
                level.Effects.Add(BuildEffect(effect));

            foreach (var effect in levelTemplate.CriticalEffects)
                level.CriticalEffects.Add(BuildEffect(effect));

            return level;
        }

        private static EffectInspection BuildEffect(EffectDice effect)
        {
            string effectName = null;
            try
            {
                if (effect.Template != null)
                    effectName = TextManager.Instance.GetText(effect.Template.DescriptionId);
            }
            catch
            {
                // TextManager may return null/throw for unknown IDs — fall back to enum name
            }

            return new EffectInspection
            {
                EffectId = (int)effect.EffectId,
                EffectName = !string.IsNullOrWhiteSpace(effectName) ? effectName : effect.EffectId.ToString(),
                Min = effect.Min,
                Max = effect.Max,
                Value = effect.Value,
                Duration = effect.Duration,
                Delay = effect.Delay,
                ZoneShape = effect.ZoneShape.ToString(),
                ZoneSize = (int)effect.ZoneSize,
                TargetMask = effect.TargetMask ?? string.Empty,
            };
        }

        private static string ResolveFrenchText(uint textId)
        {
            if (textId == 0)
                return null;

            try
            {
                var text = TextManager.Instance.GetText(textId, Languages.French);
                return string.IsNullOrWhiteSpace(text) || text == TextManager.MissingTextPlaceholder
                    ? null
                    : NormalizeLikelyMojibake(text);
            }
            catch
            {
                return null;
            }
        }

        private static string NormalizeLikelyMojibake(string text)
        {
            if (string.IsNullOrEmpty(text)
                || (text.IndexOf("Ã", StringComparison.Ordinal) < 0
                    && text.IndexOf("Â", StringComparison.Ordinal) < 0
                    && text.IndexOf("â", StringComparison.Ordinal) < 0))
            {
                return text;
            }

            try
            {
                var bytes = Encoding.GetEncoding(28591).GetBytes(text);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return text;
            }
        }
    }
}

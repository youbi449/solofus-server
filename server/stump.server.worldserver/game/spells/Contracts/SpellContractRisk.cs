using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public enum SpellContractSuspectKind
    {
        UnknownEffect,
        UnresolvedHandler,
        UnknownTargetMask,
        UnsupportedOutcome
    }

    public sealed class SpellContractSuspect
    {
        public SpellContractSuspectKind Kind { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public int SpellLevel { get; set; }
        public int EffectId { get; set; }
        public string EffectEnumName { get; set; }
        public string TargetMask { get; set; }
        public string HandlerType { get; set; }
        public string Reason { get; set; }
        public string Breed { get; set; }
        public bool IsVariant { get; set; }
        public int? VariantPairSpellId { get; set; }
        public int? CasterId { get; set; }
        public int? TargetId { get; set; }
        public int? CellId { get; set; }
        public string Context { get; set; }
        public string Source { get; set; } = "raw-contract";
        public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class SpellContractEvaluationContext
    {
        public string Breed { get; set; }
        public bool IsVariant { get; set; }
        public int? VariantPairSpellId { get; set; }
        public int? CasterId { get; set; }
        public int? TargetId { get; set; }
        public int? CellId { get; set; }
        public string Context { get; set; }
    }

    public sealed class SpellContractRiskReport
    {
        public bool IsSafeForOffense { get; set; } = true;
        public List<SpellContractSuspect> Suspects { get; } = new List<SpellContractSuspect>();

        public bool HasUnknownEffect => Suspects.Any(suspect =>
            suspect.Kind == SpellContractSuspectKind.UnknownEffect
            || suspect.Kind == SpellContractSuspectKind.UnsupportedOutcome);

        public bool HasDangerousUnknownEffect => Suspects.Any(IsDangerousUnknown);

        private static bool IsDangerousUnknown(SpellContractSuspect suspect)
        {
            if (suspect == null)
                return false;

            if (suspect.Kind == SpellContractSuspectKind.UnknownTargetMask)
                return true;
            if (suspect.Kind == SpellContractSuspectKind.UnresolvedHandler)
                return false;

            var description = ((suspect.EffectEnumName ?? string.Empty) + " "
                + (suspect.TargetMask ?? string.Empty) + " "
                + (suspect.Reason ?? string.Empty)).ToLowerInvariant();
            return description.Contains("damage")
                || description.Contains("loss")
                || description.Contains("debuff")
                || description.Contains("enemy")
                || description.Contains(",e")
                || description.StartsWith("e,")
                || string.IsNullOrWhiteSpace(suspect.TargetMask);
        }
    }

    public static class SpellContractRiskAnalyzer
    {
        public static SpellContractRiskReport Analyze(
            SpellLevelMechanicalContract level,
            bool offensive)
        {
            return Analyze(level, offensive, null);
        }

        public static SpellContractRiskReport Analyze(
            SpellLevelMechanicalContract level,
            bool offensive,
            SpellContractEvaluationContext context)
        {
            var report = new SpellContractRiskReport();
            if (level == null)
            {
                report.IsSafeForOffense = !offensive;
                report.Suspects.Add(new SpellContractSuspect
                {
                    Kind = SpellContractSuspectKind.UnknownEffect,
                    Reason = "contract.missing_level",
                    CasterId = context?.CasterId,
                    TargetId = context?.TargetId,
                    CellId = context?.CellId,
                    Context = context?.Context
                });
                return report;
            }

            if (level.HasCustomCastHandler
                && level.CustomHandlerStatus != ContractVerificationStatus.HandlerProvided)
            {
                report.Suspects.Add(new SpellContractSuspect
                {
                    Kind = SpellContractSuspectKind.UnresolvedHandler,
                    SpellId = level.SpellId,
                    SpellName = level.SpellName,
                    SpellLevel = level.SpellLevel,
                    HandlerType = level.CustomCastHandlerType,
                    Reason = "custom_handler_without_evaluator",
                    Breed = level.Breed.ToString(),
                    IsVariant = level.IsVariant,
                    VariantPairSpellId = level.VariantPairSpellId,
                    CasterId = context?.CasterId,
                    TargetId = context?.TargetId,
                    CellId = context?.CellId,
                    Context = context?.Context
                });
            }

            foreach (var effect in level.NormalEffects.Concat(level.CriticalEffects))
            {
                if (effect == null)
                    continue;

                if (effect.ForClientOnly)
                    continue;

                if (effect.Status == ContractVerificationStatus.Unsupported
                    || effect.ExpectedOutcomes.Count == 0)
                {
                    report.Suspects.Add(BuildEffectSuspect(
                        level,
                        effect,
                        SpellContractSuspectKind.UnknownEffect,
                        effect.ExpectedOutcomes.Count == 0
                            ? "effect_without_classified_outcome"
                            : "effect_not_understood",
                        context));
                }

                if (effect.ExpectedOutcomes.Any(outcome => outcome == null
                    || outcome.Status == ContractVerificationStatus.Unsupported
                    || outcome.Kind == OutcomeContractKind.Unsupported
                    || outcome.Kind == OutcomeContractKind.Unresolved))
                {
                    report.Suspects.Add(BuildEffectSuspect(
                        level,
                        effect,
                        SpellContractSuspectKind.UnsupportedOutcome,
                        "outcome_not_understood",
                        context));
                }

                if (effect.TargetPredicate != null
                    && ContainsUnknownTargetCriterion(effect.TargetPredicate))
                {
                    report.Suspects.Add(BuildEffectSuspect(
                        level,
                        effect,
                        SpellContractSuspectKind.UnknownTargetMask,
                        "target_mask_not_understood",
                        context));
                }
            }

            report.IsSafeForOffense = !offensive || report.Suspects.Count == 0;
            return report;
        }

        private static SpellContractSuspect BuildEffectSuspect(
            SpellLevelMechanicalContract level,
            SpellEffectContract effect,
            SpellContractSuspectKind kind,
            string reason,
            SpellContractEvaluationContext context)
        {
            return new SpellContractSuspect
            {
                Kind = kind,
                SpellId = level.SpellId,
                SpellName = level.SpellName,
                SpellLevel = level.SpellLevel,
                EffectId = effect.RawEffectId,
                EffectEnumName = effect.EffectEnumName,
                TargetMask = effect.TargetMask,
                HandlerType = level.CustomCastHandlerType,
                Reason = reason,
                Breed = level.Breed.ToString(),
                IsVariant = level.IsVariant,
                VariantPairSpellId = level.VariantPairSpellId,
                CasterId = context?.CasterId,
                TargetId = context?.TargetId,
                CellId = context?.CellId,
                Context = context?.Context
            };
        }

        private static bool ContainsUnknownTargetCriterion(TargetPredicateNode node)
        {
            if (node == null)
                return false;

            if (node.Kind == TargetPredicateKind.UnknownCriterion)
                return true;

            return node.Children.Any(ContainsUnknownTargetCriterion);
        }
    }

    public sealed class SpellContractSuspectJournal
    {
        private readonly object m_sync = new object();
        private readonly string m_path;
        private readonly HashSet<string> m_recordedKeys = new HashSet<string>(StringComparer.Ordinal);

        public SpellContractSuspectJournal(string path = null)
        {
            m_path = string.IsNullOrWhiteSpace(path)
                ? System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".workflow", "adventurer-spell-suspects.jsonl")
                : System.IO.Path.GetFullPath(path);
        }

        public string Path => m_path;

        public void Append(SpellContractSuspect suspect)
        {
            if (suspect == null)
                return;

            var key = string.Join("|", new[]
            {
                suspect.Kind.ToString(),
                suspect.SpellId.ToString(),
                suspect.SpellLevel.ToString(),
                suspect.EffectId.ToString(),
                suspect.HandlerType ?? string.Empty,
                suspect.Reason ?? string.Empty,
                suspect.CasterId?.ToString() ?? string.Empty,
                suspect.TargetId?.ToString() ?? string.Empty,
                suspect.CellId?.ToString() ?? string.Empty,
                suspect.Context ?? string.Empty
            });

            lock (m_sync)
            {
                if (!m_recordedKeys.Add(key))
                    return;

                var directory = System.IO.Path.GetDirectoryName(m_path);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);

                File.AppendAllText(
                    m_path,
                    JsonConvert.SerializeObject(suspect, Formatting.None) + Environment.NewLine);
            }
        }

        public void Append(IEnumerable<SpellContractSuspect> suspects)
        {
            if (suspects == null)
                return;

            foreach (var suspect in suspects)
                Append(suspect);
        }
    }
}

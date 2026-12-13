using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Understanding
{
    public sealed class SpellUnderstandingBuilder
    {
        private readonly SpellContractRegistry m_registry;

        public SpellUnderstandingBuilder()
            : this(new AdventurerSpellInventoryBuilder().BuildRegistry())
        {
        }

        public SpellUnderstandingBuilder(SpellContractRegistry registry)
        {
            m_registry = registry ?? new SpellContractRegistry();
        }

        public IReadOnlyList<SpellUnderstanding> BuildAll()
        {
            return m_registry.Spells
                .OrderBy(spell => spell.SpellId)
                .Select(BuildSpell)
                .ToList();
        }

        public SpellUnderstandingReport BuildReport()
        {
            var spells = BuildAll();
            return BuildReport(spells);
        }

        public SpellUnderstandingReport BuildReport(IReadOnlyList<SpellUnderstanding> spells)
        {
            var levels = spells.SelectMany(spell => spell.Levels).ToList();
            var effects = levels.SelectMany(level => level.Effects).ToList();
            var report = new SpellUnderstandingReport
            {
                SpellCount = spells.Count,
                LevelCount = levels.Count,
                EffectCount = effects.Count,
                UnknownEffectCount = effects.Count(effect => effect.PrimaryIntent == EffectIntentKind.Unknown),
                ConditionalEffectCount = effects.Count(effect => !effect.IsUnconditional),
                SubSpellEffectCount = effects.Count(effect => effect.SubSpellId.HasValue),
                BombEffectCount = effects.Count(effect => effect.Bomb != null),
                CustomHandlerSpellCount = spells.Count(spell => spell.HasCustomCastHandler)
            };

            foreach (var unknown in levels.SelectMany(level => level.Effects
                .Where(effect => effect.PrimaryIntent == EffectIntentKind.Unknown)
                .Select(effect => string.Format(
                    "spellId={0}, level={1}, effectId={2}, effectName={3}, targetMask='{4}'",
                    level.SpellId,
                    level.SpellLevel,
                    effect.RawEffectId,
                    effect.EffectName,
                    effect.TargetMask))))
            {
                report.UnknownEffects.Add(unknown);
            }

            return report;
        }

        public SpellUnderstanding BuildSpell(int spellId)
        {
            var contract = m_registry.Spells.FirstOrDefault(spell => spell.SpellId == spellId);
            if (contract == null)
                throw new InvalidOperationException("Spell contract not found: " + spellId);

            return BuildSpell(contract);
        }

        private SpellUnderstanding BuildSpell(SpellMechanicalContract contract)
        {
            var understanding = new SpellUnderstanding
            {
                SpellId = contract.SpellId,
                SpellName = contract.SpellName,
                HasCustomCastHandler = contract.HasCustomCastHandler,
                CustomCastHandlerType = contract.CustomCastHandlerType,
                Confidence = contract.HasCustomCastHandler
                    ? contract.CustomHandlerContract != null && contract.CustomHandlerContract.Status == ContractVerificationStatus.HandlerProvided
                        ? UnderstandingConfidence.HandlerDescribed
                        : UnderstandingConfidence.Unknown
                    : UnderstandingConfidence.Exact
            };

            foreach (var level in contract.Levels.OrderBy(level => level.SpellLevel))
                understanding.Levels.Add(BuildLevel(level));

            return understanding;
        }

        private SpellLevelUnderstanding BuildLevel(SpellLevelMechanicalContract level)
        {
            var understanding = new SpellLevelUnderstanding
            {
                SpellId = level.SpellId,
                SpellLevel = level.SpellLevel,
                SpellLevelRowId = level.SpellLevelRowId,
                Fingerprint = level.Fingerprint,
                Constraints = level.Constraints
            };

            foreach (var effect in level.NormalEffects.Concat(level.CriticalEffects))
                understanding.Effects.Add(BuildEffect(effect));

            return understanding;
        }

        private EffectUnderstanding BuildEffect(SpellEffectContract effect)
        {
            var understanding = new EffectUnderstanding
            {
                RawEffectId = effect.RawEffectId,
                EffectName = effect.EffectEnumName,
                DiceNum = effect.DiceNum,
                DiceFace = effect.DiceFace,
                Value = effect.Value,
                Duration = effect.Duration,
                Delay = effect.Delay,
                TargetMask = effect.TargetMask,
                ForClientOnly = effect.ForClientOnly,
                SubSpellId = effect.SubSpellId,
                SubSpellLevel = effect.SubSpellLevel,
                StateId = effect.StateId,
                SummonEntityId = effect.SummonEntityId,
                EffectHandlerType = effect.EffectHandlerType,
                Confidence = effect.Status == ContractVerificationStatus.Unsupported
                    ? UnderstandingConfidence.Unknown
                    : UnderstandingConfidence.Derived
            };

            foreach (var intent in DeriveIntents(effect).Distinct())
                understanding.Intents.Add(intent);

            understanding.PrimaryIntent = understanding.Intents.FirstOrDefault();
            if (understanding.PrimaryIntent == default(EffectIntentKind) && !understanding.Intents.Contains(EffectIntentKind.Unknown))
                understanding.PrimaryIntent = EffectIntentKind.Unknown;

            AddPredicateFacts(effect.TargetPredicate, understanding);
            understanding.IsUnconditional = !understanding.Conditions.Any();

            if (effect.SubSpellId.HasValue)
            {
                var subSpell = new SubSpellUnderstanding
                {
                    SpellId = effect.SubSpellId.Value,
                    SpellLevel = effect.SubSpellLevel ?? 1,
                    IsImmediate = effect.Duration == 0 && effect.Delay == 0,
                    IsDelayedOrTriggered = effect.Duration != 0 || effect.Delay != 0
                };
                foreach (var intent in ResolveSubSpellIntents(subSpell.SpellId, subSpell.SpellLevel))
                    subSpell.Intents.Add(intent);

                understanding.SubSpells.Add(subSpell);
            }

            understanding.Bomb = TryBuildBombUnderstanding(effect);
            if (understanding.Bomb != null && !understanding.Intents.Contains(EffectIntentKind.Setup))
                understanding.Intents.Add(EffectIntentKind.Setup);

            return understanding;
        }

        private IEnumerable<EffectIntentKind> ResolveSubSpellIntents(int spellId, int spellLevel)
        {
            var contract = m_registry.Spells.FirstOrDefault(spell => spell.SpellId == spellId);
            if (contract == null)
                return new[] { EffectIntentKind.Unknown };

            var level = contract.Levels.FirstOrDefault(item => item.SpellLevel == spellLevel)
                ?? contract.Levels.FirstOrDefault();
            if (level == null)
                return new[] { EffectIntentKind.Unknown };

            var intents = level.NormalEffects
                .Concat(level.CriticalEffects)
                .SelectMany(DeriveIntents)
                .Distinct()
                .ToList();
            if (intents.Count > 0)
                return intents;

            return new List<EffectIntentKind> { EffectIntentKind.Unknown };
        }

        private static IEnumerable<EffectIntentKind> DeriveIntents(SpellEffectContract effect)
        {
            if (effect.ForClientOnly)
            {
                yield return EffectIntentKind.Presentation;
                yield break;
            }

            foreach (var outcome in effect.ExpectedOutcomes)
            {
                switch (outcome.Kind)
                {
                    case OutcomeContractKind.Damage:
                        yield return IsFinisherEffect(effect) ? EffectIntentKind.Finisher : EffectIntentKind.Damage;
                        break;
                    case OutcomeContractKind.EffectiveHeal:
                        yield return EffectIntentKind.Heal;
                        break;
                    case OutcomeContractKind.EffectiveBuff:
                        yield return effect.StateTransitions.Any() ? EffectIntentKind.State : EffectIntentKind.Buff;
                        break;
                    case OutcomeContractKind.Shield:
                        yield return EffectIntentKind.Buff;
                        break;
                    case OutcomeContractKind.EffectiveDebuff:
                        yield return EffectIntentKind.Debuff;
                        break;
                    case OutcomeContractKind.Movement:
                        yield return EffectIntentKind.Movement;
                        break;
                    case OutcomeContractKind.SummonCreated:
                        yield return EffectIntentKind.Summon;
                        break;
                    case OutcomeContractKind.SetupCreated:
                        yield return effect.SubSpellId.HasValue && (effect.Duration != 0 || effect.Delay != 0)
                            ? EffectIntentKind.Trigger
                            : EffectIntentKind.Setup;
                        break;
                    case OutcomeContractKind.Removal:
                        yield return EffectIntentKind.Dispel;
                        break;
                    case OutcomeContractKind.NoEffect:
                        yield return EffectIntentKind.Technical;
                        break;
                    case OutcomeContractKind.Unsupported:
                    case OutcomeContractKind.Unresolved:
                        yield return EffectIntentKind.Unknown;
                        break;
                }
            }
        }

        private static bool IsFinisherEffect(SpellEffectContract effect)
        {
            var name = effect.EffectEnumName ?? string.Empty;
            return name.IndexOf("Kill", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("PerHPLost", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Punishment", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void AddPredicateFacts(TargetPredicateNode node, EffectUnderstanding understanding)
        {
            if (node == null)
                return;

            if (!understanding.TargetPredicateKinds.Contains(node.Kind))
                understanding.TargetPredicateKinds.Add(node.Kind);

            switch (node.Kind)
            {
                case TargetPredicateKind.NearPortal:
                    understanding.RequiresPortal = true;
                    AddCondition(understanding, "target:near-portal");
                    break;
                case TargetPredicateKind.NotNearPortal:
                    AddCondition(understanding, "target:not-near-portal");
                    break;
                case TargetPredicateKind.TelefragEligible:
                    understanding.RequiresTelefrag = true;
                    AddCondition(understanding, "target:telefrag-eligible");
                    break;
                case TargetPredicateKind.JustSummoned:
                    understanding.RequiresJustSummoned = true;
                    AddCondition(understanding, "target:just-summoned");
                    break;
                case TargetPredicateKind.HasState:
                    AddCondition(understanding, "target:has-state:" + node.Value);
                    break;
                case TargetPredicateKind.NotHasState:
                    AddCondition(understanding, "target:not-has-state:" + node.Value);
                    break;
                case TargetPredicateKind.MonsterId:
                    AddCondition(understanding, "target:monster:" + node.Value);
                    break;
                case TargetPredicateKind.NotMonsterId:
                    AddCondition(understanding, "target:not-monster:" + node.Value);
                    break;
                case TargetPredicateKind.BreedId:
                    AddCondition(understanding, "target:breed:" + node.Value);
                    break;
                case TargetPredicateKind.NotBreedId:
                    AddCondition(understanding, "target:not-breed:" + node.Value);
                    break;
                case TargetPredicateKind.LifeAbove:
                    AddCondition(understanding, "target:life-above:" + node.Value);
                    break;
                case TargetPredicateKind.LifeBelow:
                    AddCondition(understanding, "target:life-below:" + node.Value);
                    break;
                case TargetPredicateKind.AppliesToCaster:
                    understanding.IsCasterPredicate = true;
                    AddCondition(understanding, "caster:predicate");
                    break;
                case TargetPredicateKind.UnknownCriterion:
                    AddCondition(understanding, "target:unknown:" + node.Value);
                    break;
            }

            foreach (var child in node.Children)
                AddPredicateFacts(child, understanding);
        }

        private static void AddCondition(EffectUnderstanding understanding, string condition)
        {
            if (!string.IsNullOrWhiteSpace(condition) && !understanding.Conditions.Contains(condition))
                understanding.Conditions.Add(condition);
        }

        private static BombUnderstanding TryBuildBombUnderstanding(SpellEffectContract effect)
        {
            var name = effect.EffectEnumName ?? string.Empty;
            var handler = effect.EffectHandlerType ?? string.Empty;
            if (name.IndexOf("Bomb", StringComparison.OrdinalIgnoreCase) < 0
                && handler.IndexOf("Bomb", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            SpellBombTemplate template = null;
            try
            {
                template = SpellManager.Instance.GetSpellBombTemplate(effect.DiceNum);
            }
            catch
            {
            }

            if (template == null)
                return null;

            return new BombUnderstanding
            {
                BombId = template.Id,
                InstantSpellId = template.InstantSpellId,
                ChainReactionSpellId = template.ChainReactionSpellId,
                ExplosionSpellId = template.ExplodSpellId,
                WallId = template.WallId,
                ComboCoeff = template.ComboCoeff
            };
        }
    }
}

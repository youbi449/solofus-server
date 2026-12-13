using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Breeds;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class AdventurerSpellInventoryBuilder
    {
        public AdventurerSpellInventoryReport BuildInventory()
        {
            var report = new AdventurerSpellInventoryReport();
            var traversedSpellBreeds = new HashSet<Tuple<int, int>>();
            var spellQueue = new Queue<QueuedSpell>();

            foreach (var breedId in BreedManager.AvailableBreeds.OrderBy(breed => (int)breed))
            {
                var breed = BreedManager.Instance.GetBreed(breedId);
                var breedEntry = new AdventurerBreedSpellInventory
                {
                    BreedId = (int)breedId,
                    BreedName = breedId.ToString(),
                    SpellSlots = breed?.Spells?.Count ?? 0
                };
                report.Breeds.Add(breedEntry);

                if (breed?.Spells == null)
                    continue;

                foreach (var breedSpell in breed.Spells.OrderBy(spell => spell.ObtainLevel).ThenBy(spell => spell.Spell))
                {
                    EnqueueBreedSpell(spellQueue, breedId, breedSpell.Spell, false, breedSpell.VariantId, breedSpell.ObtainLevel);
                    EnqueueBreedSpell(spellQueue, breedId, breedSpell.VariantId, true, breedSpell.Spell, breedSpell.VariantLevel);
                }
            }

            while (spellQueue.Count > 0)
            {
                var queued = spellQueue.Dequeue();
                if (queued.SpellId <= 0)
                    continue;

                var template = SpellManager.Instance.GetSpellTemplate(queued.SpellId);
                if (template == null)
                {
                    if (!report.UnresolvedSpellIds.Contains(queued.SpellId))
                        report.UnresolvedSpellIds.Add(queued.SpellId);
                    continue;
                }

                var inventorySpell = BuildInventorySpell(template, queued);
                var existing = report.Spells.FirstOrDefault(spell => spell.SpellId == template.Id);
                if (existing == null)
                    report.Spells.Add(inventorySpell);
                else
                    MergeCoverage(existing, inventorySpell);

                if (traversedSpellBreeds.Add(Tuple.Create(template.Id, (int)queued.Breed)))
                {
                    foreach (var subSpell in inventorySpell.SubSpells)
                    {
                        spellQueue.Enqueue(new QueuedSpell(subSpell.SpellId, queued.Breed, false, null, 0, queued.Depth + 1, "sub-spell"));
                    }
                }
            }

            FinalizeReport(report);
            return report;
        }

        public SpellContractRegistry BuildRegistry()
        {
            var registry = new SpellContractRegistry();
            foreach (var spell in BuildInventory().Spells)
            {
                var template = SpellManager.Instance.GetSpellTemplate(spell.SpellId);
                if (template == null)
                    continue;

                var contract = BuildSpellContract(template, spell.Coverage.FirstOrDefault());
                registry.Add(contract);
            }

            return registry;
        }

        public SpellLevelMechanicalContract BuildCurrentLevelContract(
            Game.Spells.Spell spell,
            PlayableBreedEnum breed)
        {
            if (spell?.Template == null || spell.CurrentSpellLevel == null)
                return null;

            var queued = new QueuedSpell(
                spell.Id,
                breed,
                false,
                null,
                0,
                0,
                "runtime");
            return BuildLevelContract(
                spell.Template,
                spell.CurrentSpellLevel,
                spell.CurrentLevel,
                queued);
        }

        private static void EnqueueBreedSpell(Queue<QueuedSpell> queue, PlayableBreedEnum breed, int spellId, bool isVariant, int? pairSpellId, int obtainLevel)
        {
            if (spellId <= 0)
                return;

            queue.Enqueue(new QueuedSpell(spellId, breed, isVariant, pairSpellId, obtainLevel, 0, "breed"));
        }

        private AdventurerSpellInventoryEntry BuildInventorySpell(SpellTemplate template, QueuedSpell queued)
        {
            var entry = new AdventurerSpellInventoryEntry
            {
                SpellId = template.Id,
                SpellName = template.Name,
                TypeId = (int)template.TypeId,
                HasCustomCastHandler = SpellManager.Instance.HasCustomCastHandler(template.Id),
                CustomCastHandlerType = SpellManager.Instance.GetCastHandlerTypeName(template.Id),
                CustomHandlerContractStatus = SpellManager.Instance.HasCustomCastHandler(template.Id)
                    ? ContractVerificationStatus.Unresolved.ToString()
                    : null,
            };
            entry.Coverage.Add(new AdventurerSpellCoverage
            {
                BreedId = (int)queued.Breed,
                BreedName = queued.Breed.ToString(),
                IsVariant = queued.IsVariant,
                VariantPairSpellId = queued.PairSpellId,
                ObtainLevel = queued.ObtainLevel,
                Source = queued.Source
            });

            var levelNumber = 1;
            foreach (var level in SpellManager.Instance.GetSpellLevels(template).OrderBy(level => level.MinPlayerLevel).ThenBy(level => level.Id))
            {
                var contract = BuildLevelContract(template, level, levelNumber, queued);
                entry.Levels.Add(new AdventurerSpellLevelInventory
                {
                    Level = levelNumber,
                    LevelRowId = level.Id,
                    MinPlayerLevel = level.MinPlayerLevel,
                    Fingerprint = contract.Fingerprint,
                    NormalEffectCount = contract.NormalEffects.Count,
                    CriticalEffectCount = contract.CriticalEffects.Count
                });

                AddEffectFacts(entry, contract.NormalEffects);
                AddEffectFacts(entry, contract.CriticalEffects);

                foreach (var effect in contract.NormalEffects.Concat(contract.CriticalEffects))
                {
                    if (effect.SubSpellId.HasValue)
                    {
                        if (!entry.SubSpells.Any(sub => sub.SpellId == effect.SubSpellId.Value))
                        {
                            entry.SubSpells.Add(new AdventurerSubSpellInventory
                            {
                                SpellId = effect.SubSpellId.Value,
                                SpellLevel = effect.SubSpellLevel ?? 1,
                                SourceEffectId = effect.RawEffectId
                            });
                        }
                    }
                }

                levelNumber++;
            }

            DescribeInventoryCustomHandler(entry);

            return entry;
        }

        private static void AddEffectFacts(AdventurerSpellInventoryEntry entry, IEnumerable<SpellEffectContract> effects)
        {
            foreach (var effect in effects)
            {
                AddUnique(entry.EffectIds, effect.RawEffectId);
                AddUnique(entry.EffectNames, effect.EffectEnumName);
                AddUnique(entry.TargetMasks, effect.TargetMask);
                AddTargetPredicateKinds(entry, effect.TargetPredicate);
                AddUnique(entry.EffectHandlerTypes, effect.EffectHandlerType);

                if (effect.Status == ContractVerificationStatus.Unsupported)
                    AddUnique(entry.UnsupportedEffectIds, effect.RawEffectId);
                if (effect.TargetPredicate != null && HasUnknownCriterion(effect.TargetPredicate))
                    AddUnique(entry.UnknownTargetMasks, effect.TargetMask);
            }
        }

        private static bool HasUnknownCriterion(TargetPredicateNode node)
        {
            return node != null
                && (node.Kind == TargetPredicateKind.UnknownCriterion || node.Children.Any(HasUnknownCriterion));
        }

        private static void AddTargetPredicateKinds(AdventurerSpellInventoryEntry entry, TargetPredicateNode node)
        {
            if (node == null)
                return;

            AddUnique(entry.TargetPredicateKinds, node.Kind.ToString());

            foreach (var child in node.Children)
                AddTargetPredicateKinds(entry, child);
        }

        private static void MergeCoverage(AdventurerSpellInventoryEntry existing, AdventurerSpellInventoryEntry incoming)
        {
            foreach (var coverage in incoming.Coverage)
            {
                if (!existing.Coverage.Any(item => item.BreedId == coverage.BreedId
                    && item.IsVariant == coverage.IsVariant
                    && item.Source == coverage.Source))
                {
                    existing.Coverage.Add(coverage);
                }
            }
        }

        private static void FinalizeReport(AdventurerSpellInventoryReport report)
        {
            report.BreedCount = report.Breeds.Count;
            report.SpellCount = report.Spells.Count;
            report.VariantCount = report.Spells.SelectMany(spell => spell.Coverage).Count(coverage => coverage.IsVariant);
            report.LevelCount = report.Spells.Sum(spell => spell.Levels.Count);
            report.UniqueFingerprintCount = report.Spells.SelectMany(spell => spell.Levels).Select(level => level.Fingerprint).Distinct().Count();
            report.CustomHandlerCount = report.Spells.Count(spell => spell.HasCustomCastHandler);
            report.SubSpellCount = report.Spells.SelectMany(spell => spell.SubSpells).Select(sub => sub.SpellId).Distinct().Count();
            report.EffectIds.AddRange(report.Spells.SelectMany(spell => spell.EffectIds).Distinct().OrderBy(id => id));
            report.TargetMasks.AddRange(report.Spells.SelectMany(spell => spell.TargetMasks).Where(mask => !string.IsNullOrWhiteSpace(mask)).Distinct().OrderBy(mask => mask));
            report.TargetPredicateKinds.AddRange(report.Spells.SelectMany(spell => spell.TargetPredicateKinds).Where(kind => !string.IsNullOrWhiteSpace(kind)).Distinct().OrderBy(kind => kind));
            report.UnknownTargetMasks.AddRange(report.Spells.SelectMany(spell => spell.UnknownTargetMasks).Where(mask => !string.IsNullOrWhiteSpace(mask)).Distinct().OrderBy(mask => mask));
            report.UnresolvedCustomHandlers.AddRange(report.Spells
                .Where(spell => spell.HasCustomCastHandler
                    && spell.CustomHandlerContractStatus != ContractVerificationStatus.HandlerProvided.ToString())
                .Select(spell => string.Format(
                    "spellId={0}, spellName={1}, handler={2}, status={3}",
                    spell.SpellId,
                    spell.SpellName,
                    spell.CustomCastHandlerType,
                    spell.CustomHandlerContractStatus))
                .OrderBy(entry => entry));

            foreach (var breed in report.Breeds)
            {
                var breedSpellIds = report.Spells
                    .Where(spell => spell.Coverage.Any(coverage => coverage.BreedId == breed.BreedId))
                    .Select(spell => spell.SpellId)
                    .Distinct()
                    .ToList();
                breed.SpellCount = breedSpellIds.Count;
                breed.VariantCount = report.Spells.SelectMany(spell => spell.Coverage).Count(coverage => coverage.BreedId == breed.BreedId && coverage.IsVariant);
                breed.LevelCount = report.Spells
                    .Where(spell => breedSpellIds.Contains(spell.SpellId))
                    .Sum(spell => spell.Levels.Count);
                breed.UniqueFingerprintCount = report.Spells
                    .Where(spell => breedSpellIds.Contains(spell.SpellId))
                    .SelectMany(spell => spell.Levels)
                    .Select(level => level.Fingerprint)
                    .Distinct()
                    .Count();
            }
        }

        private SpellMechanicalContract BuildSpellContract(SpellTemplate template, AdventurerSpellCoverage coverage)
        {
            var contract = new SpellMechanicalContract
            {
                SpellId = template.Id,
                SpellName = template.Name,
                TypeId = (int)template.TypeId,
                HasCustomCastHandler = SpellManager.Instance.HasCustomCastHandler(template.Id),
                CustomCastHandlerType = SpellManager.Instance.GetCastHandlerTypeName(template.Id)
            };

            var levelNumber = 1;
            foreach (var level in SpellManager.Instance.GetSpellLevels(template).OrderBy(level => level.MinPlayerLevel).ThenBy(level => level.Id))
            {
                var queued = new QueuedSpell(
                    template.Id,
                    coverage != null ? (PlayableBreedEnum)coverage.BreedId : PlayableBreedEnum.UNDEFINED,
                    coverage != null && coverage.IsVariant,
                    coverage?.VariantPairSpellId,
                    coverage?.ObtainLevel ?? 0,
                    0,
                    coverage?.Source ?? "registry");
                contract.Levels.Add(BuildLevelContract(template, level, levelNumber++, queued));
            }

            if (contract.HasCustomCastHandler)
                SpellContractProviderRegistry.Instance.TryDescribe(contract);

            return contract;
        }

        private static void DescribeInventoryCustomHandler(AdventurerSpellInventoryEntry entry)
        {
            if (entry == null || !entry.HasCustomCastHandler)
                return;

            var contract = new SpellMechanicalContract
            {
                SpellId = entry.SpellId,
                SpellName = entry.SpellName,
                TypeId = entry.TypeId,
                HasCustomCastHandler = true,
                CustomCastHandlerType = entry.CustomCastHandlerType
            };

            SpellContractProviderRegistry.Instance.TryDescribe(contract);
            if (contract.CustomHandlerContract == null)
                return;

            entry.CustomHandlerContractStatus = contract.CustomHandlerContract.Status.ToString();
            entry.CustomHandlerContractProvider = contract.CustomHandlerContract.ProviderType;
        }

        private SpellLevelMechanicalContract BuildLevelContract(SpellTemplate template, SpellLevelTemplate level, int levelNumber, QueuedSpell queued)
        {
            var hasCustomHandler = SpellManager.Instance.HasCustomCastHandler(template.Id);
            var contract = new SpellLevelMechanicalContract
            {
                SpellId = template.Id,
                SpellName = template.Name,
                SpellLevel = levelNumber,
                SpellLevelRowId = level.Id,
                Breed = queued.Breed,
                IsVariant = queued.IsVariant,
                VariantPairSpellId = queued.PairSpellId,
                Source = queued.Source,
                HasCustomCastHandler = hasCustomHandler,
                CustomCastHandlerType = SpellManager.Instance.GetCastHandlerTypeName(template.Id),
                CustomHandlerStatus = hasCustomHandler
                    ? ResolveCustomHandlerStatus(template)
                    : ContractVerificationStatus.AutoDerived
            };

            contract.Constraints = BuildConstraints(level);

            foreach (var effect in level.Effects)
                contract.NormalEffects.Add(BuildEffectContract(effect, template));

            foreach (var effect in level.CriticalEffects)
                contract.CriticalEffects.Add(BuildEffectContract(effect, template));

            contract.Fingerprint = ComputeFingerprint(contract);
            return contract;
        }

        private static ContractVerificationStatus ResolveCustomHandlerStatus(SpellTemplate template)
        {
            if (template == null || !SpellManager.Instance.HasCustomCastHandler(template.Id))
                return ContractVerificationStatus.AutoDerived;

            var spellContract = new SpellMechanicalContract
            {
                SpellId = template.Id,
                SpellName = template.Name,
                TypeId = (int)template.TypeId,
                HasCustomCastHandler = true,
                CustomCastHandlerType = SpellManager.Instance.GetCastHandlerTypeName(template.Id)
            };

            SpellContractProviderRegistry.Instance.TryDescribe(spellContract);
            return spellContract.CustomHandlerContract?.Status ?? ContractVerificationStatus.Unresolved;
        }

        private static SpellCastConstraintContract BuildConstraints(SpellLevelTemplate level)
        {
            var constraints = new SpellCastConstraintContract
            {
                ApCost = level.ApCost,
                MinRange = level.MinRange,
                MaxRange = level.Range,
                LineOfSight = level.CastTestLos,
                CastInLine = level.CastInLine,
                CastInDiagonal = level.CastInDiagonal,
                RangeCanBeBoosted = level.RangeCanBeBoosted,
                NeedFreeCell = level.NeedFreeCell,
                NeedTakenCell = level.NeedTakenCell,
                NeedVisibleEntity = level.NeedVisibleEntity,
                NeedCellWithoutPortal = level.NeedCellWithoutPortal,
                PortalProjectionForbidden = level.PortalProjectionForbidden,
                NeedFreeTrapCell = level.NeedFreeTrapCell,
                MaxCastPerTurn = level.MaxCastPerTurn,
                MaxCastPerTarget = level.MaxCastPerTarget,
                InitialCooldown = level.InitialCooldown,
                GlobalCooldown = level.GlobalCooldown,
                MinCastInterval = level.MinCastInterval,
                CriticalHitProbability = level.CriticalHitProbability,
                CriticalFailureProbability = level.CriticalFailureProbability,
                MaxStack = level.MaxStack,
                MinPlayerLevel = level.MinPlayerLevel,
                CriticalFailureEndsTurn = level.CriticalFailureEndsTurn,
                HideEffects = level.HideEffects,
                Hidden = level.Hidden,
                StatesCriterion = level.StatesCriterion ?? string.Empty
            };

            constraints.StatesRequired.AddRange(ParseStateCsv(level.StatesRequiredCSV, "StatesRequired", level));
            constraints.StatesAuthorized.AddRange(ParseStateCsv(level.StatesAuthorizedCSV, "StatesAuthorized", level));
            constraints.StatesForbidden.AddRange(ParseStateCsv(level.StatesForbiddenCSV, "StatesForbidden", level));
            if (!string.IsNullOrWhiteSpace(level.AdditionalEffectsZonesCSV))
            {
                constraints.AdditionalEffectsZones.AddRange(level.AdditionalEffectsZones
                    .Where(zone => !string.IsNullOrWhiteSpace(zone)));
            }
            return constraints;
        }

        private static IEnumerable<int> ParseStateCsv(string csv, string field, SpellLevelTemplate level)
        {
            if (string.IsNullOrWhiteSpace(csv))
                return Enumerable.Empty<int>();

            var values = new List<int>();
            foreach (var rawPart in csv.Split(','))
            {
                var part = rawPart.Trim();
                if (string.IsNullOrWhiteSpace(part))
                    continue;

                int value;
                if (!int.TryParse(part, out value))
                {
                    throw new FormatException(string.Format(
                        "Invalid {0} value '{1}' on spellLevel={2} spellId={3}",
                        field,
                        part,
                        level.Id,
                        level.SpellId));
                }

                values.Add(value);
            }

            return values;
        }

        private static SpellEffectContract BuildEffectContract(EffectDice effect, SpellTemplate template)
        {
            var effectId = (EffectsEnum)effect.EffectId;
            var category = EffectCategoryMapper.IsTechnicalMissingExecuteSpell(effect)
                ? EffectCategory.Technical
                : EffectCategoryMapper.GetCategory(effectId);
            var contract = new SpellEffectContract
            {
                RawEffectId = (int)effect.EffectId,
                Uid = effect.Uid,
                EffectEnumName = effect.EffectId.ToString(),
                DiceNum = effect.DiceNum,
                DiceFace = effect.DiceFace,
                Value = effect.Value,
                Modificator = effect.Modificator,
                Duration = effect.Duration,
                Delay = effect.Delay,
                Random = effect.Random,
                Group = effect.Group,
                Hidden = effect.Hidden,
                SpellId = effect.SpellId,
                Order = effect.Order,
                Triggers = effect.Triggers,
                Trigger = effect.Trigger,
                Dispellable = effect.Dispellable,
                ForClientOnly = effect.ForClientOnly,
                EffectElement = effect.EffectElement,
                TargetMask = effect.TargetMask ?? string.Empty,
                TargetPredicate = BuildTargetPredicate(effect),
                ZoneShape = effect.ZoneShape.ToString(),
                ZoneSize = effect.ZoneSize,
                ZoneMinSize = effect.ZoneMinSize,
                ZoneEfficiencyPercent = effect.ZoneEfficiencyPercent,
                ZoneMaxEfficiency = effect.ZoneMaxEfficiency,
                EffectHandlerType = EffectManager.Instance.GetSpellEffectHandlerTypeName(effectId),
                CustomCastHandlerType = SpellManager.Instance.GetCastHandlerTypeName(template.Id),
                Source = "server",
                Status = effect.ForClientOnly
                    ? ContractVerificationStatus.ClientOnly
                    : category == EffectCategory.None
                        ? ContractVerificationStatus.Unsupported
                        : ContractVerificationStatus.AutoDerived
            };

            if (effect.EffectFix != null)
            {
                contract.EffectFix = new SpellEffectFixContract
                {
                    Id = effect.EffectFix.Id,
                    SpellId = effect.EffectFix.SpellId,
                    SpellLevelId = effect.EffectFix.SpellLevelId,
                    EffectId = effect.EffectFix.EffectId,
                    EffectIndex = effect.EffectFix.EffectIndex,
                    TriggerBuffDuration = effect.EffectFix.TriggerBuffDuration,
                    Dispellable = effect.EffectFix.Dispellable,
                    ActionId = effect.EffectFix.ActionId,
                    ClientEffectId = effect.EffectFix.ClientEffectId,
                    Priority = effect.EffectFix.Priority
                };
            }

            DeriveEffectFacts(effect, category, contract);
            return contract;
        }

        private static void DeriveEffectFacts(EffectDice effect, EffectCategory category, SpellEffectContract contract)
        {
            // A client-only effect can carry a spell-looking payload for the
            // UI, but it is not an executable server edge. Keep it visible
            // as client data while preventing it from polluting the runtime
            // sub-spell graph or unresolved executable-spell audit.
            if (contract.Status == ContractVerificationStatus.ClientOnly)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract
                {
                    Kind = OutcomeContractKind.NoEffect,
                    Detail = "ClientOnly"
                });
                return;
            }

            int executedSubSpellId;
            int executedSubSpellLevel;
            if (EffectCategoryMapper.TryGetExecutedSubSpell(effect, out executedSubSpellId, out executedSubSpellLevel))
            {
                contract.SubSpellId = executedSubSpellId;
                contract.SubSpellLevel = executedSubSpellLevel;
            }

            if (EffectCategoryMapper.IsDamage(category))
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Damage });
            else if (EffectCategoryMapper.IsHeal(category))
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.EffectiveHeal });
            else if (category == EffectCategory.BuffShield)
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Shield });
            else if (EffectCategoryMapper.IsBuff(category))
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.EffectiveBuff });
            else if (category == EffectCategory.AddState || category == EffectCategory.RemoveState)
            {
                var stateId = effect.DiceNum > 0 ? effect.DiceNum : effect.Value;
                contract.StateId = stateId;
                contract.ExpectedOutcomes.Add(new OutcomeContract
                {
                    Kind = category == EffectCategory.AddState
                        ? OutcomeContractKind.EffectiveBuff
                        : OutcomeContractKind.Removal,
                    Detail = category.ToString()
                });
                contract.StateTransitions.Add(new StateTransitionContract
                {
                    Operation = category == EffectCategory.AddState ? "Add" : "Remove",
                    StateId = stateId,
                    Duration = effect.Duration
                });
            }
            else if (category == EffectCategory.Dispel)
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Removal, Detail = category.ToString() });
            else if (EffectCategoryMapper.IsDebuff(category) || EffectCategoryMapper.IsControl(category))
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.EffectiveDebuff });
            else if (EffectCategoryMapper.IsMovement(category))
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.Movement });
            else if (EffectCategoryMapper.IsSummon(category))
            {
                contract.SummonEntityId = effect.DiceNum;
                contract.ExpectedOwnership = "caster";
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SummonCreated });
                contract.EntityTransitions.Add(new EntityTransitionContract
                {
                    Operation = "Create",
                    EntityId = effect.DiceNum,
                    Ownership = "caster"
                });
            }
            else if (category == EffectCategory.CastAnotherSpell)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SetupCreated, Detail = "CastAnotherSpell" });
            }
            else if (category == EffectCategory.Glyph || category == EffectCategory.Trap || category == EffectCategory.Portal || category == EffectCategory.Rune || category == EffectCategory.TriggerBuff)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SetupCreated, Detail = category.ToString() });
            }
            else if (category == EffectCategory.SpellModifier
                || category == EffectCategory.RandomModifier
                || category == EffectCategory.ClassResource)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.SetupCreated, Detail = category.ToString() });
            }
            else if (category == EffectCategory.Appearance || category == EffectCategory.Technical)
            {
                // Presentation/technical effects are semantically understood
                // but have no tactical outcome for the Adventurer planner.
                contract.ExpectedOutcomes.Add(new OutcomeContract
                {
                    Kind = OutcomeContractKind.NoEffect,
                    Detail = category.ToString()
                });
            }
            else if (category == EffectCategory.Rollback)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract { Kind = OutcomeContractKind.EffectiveBuff, Detail = category.ToString() });
            }
            else if (category == EffectCategory.None)
            {
                contract.ExpectedOutcomes.Add(new OutcomeContract
                {
                    Kind = OutcomeContractKind.Unsupported,
                    Status = ContractVerificationStatus.Unsupported
                });
            }
        }

        private static TargetPredicateNode BuildTargetPredicate(EffectDice effect)
        {
            var rawMask = effect.TargetMask ?? string.Empty;
            var root = new TargetPredicateNode
            {
                Kind = TargetPredicateKind.And,
                Raw = rawMask
            };

            if (IsDefaultAllTargetMask(rawMask))
            {
                root.Kind = TargetPredicateKind.AllTargets;
                return root;
            }

            var criteria = ParseTargetMask(rawMask);
            if (criteria.Count == 0)
            {
                root.Kind = TargetPredicateKind.UnknownCriterion;
                root.Value = rawMask;
                return root;
            }

            foreach (var group in criteria.GroupBy(entry => entry.Criterion.GetType()))
            {
                var children = group.Select(entry => BuildTargetPredicate(entry.Criterion, entry.Raw)).ToList();

                if (children.Count == 1)
                {
                    root.Children.Add(children[0]);
                    continue;
                }

                var groupNode = new TargetPredicateNode
                {
                    Kind = group.First().Criterion.IsDisjonction ? TargetPredicateKind.Or : TargetPredicateKind.And,
                    Raw = string.Join(",", group.Select(entry => entry.Raw))
                };

                foreach (var child in children)
                    groupNode.Children.Add(child);

                root.Children.Add(groupNode);
            }

            return root;
        }

        private static bool IsDefaultAllTargetMask(string targetMask)
        {
            return string.IsNullOrWhiteSpace(targetMask)
                || string.Equals(targetMask, "a,A", StringComparison.Ordinal)
                || string.Equals(targetMask, "A,a", StringComparison.Ordinal);
        }

        private static List<ParsedTargetCriterion> ParseTargetMask(string targetMask)
        {
            return targetMask
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(token => new ParsedTargetCriterion(token, TargetCriterion.ParseCriterion(token)))
                .ToList();
        }

        private static TargetPredicateNode BuildTargetPredicate(TargetCriterion criterion, string raw)
        {
            var node = BuildTargetPredicateCore(criterion, raw);

            if (!AppliesToCaster(criterion))
                return node;

            var casterNode = new TargetPredicateNode
            {
                Kind = TargetPredicateKind.AppliesToCaster,
                Raw = raw
            };
            casterNode.Children.Add(node);

            return casterNode;
        }

        private static TargetPredicateNode BuildTargetPredicateCore(TargetCriterion criterion, string raw)
        {
            var node = new TargetPredicateNode
            {
                Raw = raw,
                Value = criterion?.GetType().Name
            };

            if (criterion == null)
            {
                node.Kind = TargetPredicateKind.UnknownCriterion;
                return node;
            }

            var targetType = criterion as TargetTypeCriterion;
            if (targetType != null)
            {
                node.Kind = TargetPredicateKind.TargetType;
                node.Value = targetType.TargetType.ToString();
                return node;
            }

            var state = criterion as StateCriterion;
            if (state != null)
            {
                node.Kind = state.Required ? TargetPredicateKind.HasState : TargetPredicateKind.NotHasState;
                node.Value = state.State.ToString();
                return node;
            }

            var monster = criterion as MonsterCriterion;
            if (monster != null)
            {
                node.Kind = monster.Required ? TargetPredicateKind.MonsterId : TargetPredicateKind.NotMonsterId;
                node.Value = monster.MonsterId.ToString();
                return node;
            }

            var breed = criterion as BreedCriterion;
            if (breed != null)
            {
                node.Kind = breed.Required ? TargetPredicateKind.BreedId : TargetPredicateKind.NotBreedId;
                node.Value = breed.Breed.ToString();
                return node;
            }

            var life = criterion as LifeCriterion;
            if (life != null)
            {
                node.Kind = life.MustBeGreater ? TargetPredicateKind.LifeAbove : TargetPredicateKind.LifeBelow;
                node.Value = life.LifePercent.ToString();
                return node;
            }

            var summoner = criterion as SummonerCriterion;
            if (summoner != null)
            {
                node.Kind = summoner.Required ? TargetPredicateKind.IsSummoner : TargetPredicateKind.NotSummoner;
                return node;
            }

            var summonCapacity = criterion as SummonCapacityCriterion;
            if (summonCapacity != null)
            {
                node.Kind = summonCapacity.RequiresFreeSlot
                    ? TargetPredicateKind.HasFreeSummonSlot
                    : TargetPredicateKind.SummonLimitReached;
                return node;
            }

            var lastAttacker = criterion as LastAttackerCriterion;
            if (lastAttacker != null)
            {
                node.Kind = lastAttacker.Required ? TargetPredicateKind.LastAttacker : TargetPredicateKind.NotLastAttacker;
                return node;
            }

            if (criterion is CarriedCriterion)
                node.Kind = TargetPredicateKind.Carried;
            else if (criterion is PortalCriterion)
                node.Kind = TargetPredicateKind.NearPortal;
            else if (criterion is NoPortalCriterion)
                node.Kind = TargetPredicateKind.NotNearPortal;
            else if (criterion is TelefragCriterion)
                node.Kind = TargetPredicateKind.TelefragEligible;
            else if (criterion is JustSummonedCriterion)
                node.Kind = TargetPredicateKind.JustSummoned;
            else if (criterion is ClientIgnoredCriterion)
                node.Kind = TargetPredicateKind.ClientIgnored;
            else if (criterion is UnknownCriterion)
            {
                node.Kind = TargetPredicateKind.UnknownCriterion;
                node.Value = ((UnknownCriterion)criterion).Criterion;
            }
            else
                node.Kind = TargetPredicateKind.UnknownCriterion;

            return node;
        }

        private static bool AppliesToCaster(TargetCriterion criterion)
        {
            var targetType = criterion as TargetTypeCriterion;
            if (targetType != null)
                return targetType.Caster;

            var state = criterion as StateCriterion;
            if (state != null)
                return state.Caster;

            var monster = criterion as MonsterCriterion;
            if (monster != null)
                return monster.Caster;

            var breed = criterion as BreedCriterion;
            if (breed != null)
                return breed.Caster;

            var summonCapacity = criterion as SummonCapacityCriterion;
            if (summonCapacity != null)
                return summonCapacity.Caster;

            return false;
        }

        private sealed class ParsedTargetCriterion
        {
            public ParsedTargetCriterion(string raw, TargetCriterion criterion)
            {
                Raw = raw;
                Criterion = criterion;
            }

            public string Raw { get; }
            public TargetCriterion Criterion { get; }
        }

        private static string ComputeFingerprint(SpellLevelMechanicalContract level)
        {
            var sb = new StringBuilder();
            var c = level.Constraints;
            sb.Append(c.ApCost).Append('|').Append(c.MinRange).Append('|').Append(c.MaxRange).Append('|')
                .Append(c.LineOfSight).Append('|').Append(c.CastInLine).Append('|').Append(c.CastInDiagonal).Append('|')
                .Append(c.RangeCanBeBoosted).Append('|').Append(c.NeedFreeCell).Append('|').Append(c.NeedTakenCell).Append('|')
                .Append(c.NeedVisibleEntity).Append('|').Append(c.NeedCellWithoutPortal).Append('|')
                .Append(c.PortalProjectionForbidden).Append('|')
                .Append(c.NeedFreeTrapCell).Append('|').Append(c.MaxCastPerTurn).Append('|').Append(c.MaxCastPerTarget).Append('|')
                .Append(c.InitialCooldown).Append('|').Append(c.GlobalCooldown).Append('|').Append(c.MinCastInterval).Append('|')
                .Append(c.CriticalHitProbability).Append('|').Append(c.CriticalFailureProbability).Append('|')
                .Append(c.MaxStack).Append('|').Append(c.MinPlayerLevel).Append('|')
                .Append(c.CriticalFailureEndsTurn).Append('|').Append(c.HideEffects).Append('|').Append(c.Hidden).Append('|')
                .Append(NormalizeStateCriterion(c.StatesCriterion)).Append('|')
                .Append(string.Join(",", c.StatesRequired.OrderBy(x => x))).Append('|')
                .Append(string.Join(",", c.StatesAuthorized.OrderBy(x => x))).Append('|')
                .Append(string.Join(",", c.StatesForbidden.OrderBy(x => x))).Append('|')
                .Append(string.Join(",", c.AdditionalEffectsZones.OrderBy(x => x))).Append('|');
            AppendEffectFingerprint(sb, "N", level.NormalEffects);
            AppendEffectFingerprint(sb, "C", level.CriticalEffects);

            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return string.Concat(bytes.Select(b => b.ToString("x2"))).Substring(0, 16);
            }
        }

        private static string NormalizeStateCriterion(string value)
        {
            var normalized = (value ?? string.Empty).Trim();
            return string.Equals(normalized, "null", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : normalized;
        }

        private static void AppendEffectFingerprint(StringBuilder sb, string label, IEnumerable<SpellEffectContract> effects)
        {
            sb.Append(label).Append(':');
            foreach (var effect in effects
                .OrderBy(effect => effect.RawEffectId)
                .ThenBy(effect => effect.DiceNum)
                .ThenBy(effect => effect.DiceFace)
                .ThenBy(effect => effect.Value)
                .ThenBy(effect => effect.Duration)
                .ThenBy(effect => effect.Delay)
                .ThenBy(effect => effect.TargetMask)
                .ThenBy(effect => effect.ZoneShape)
                .ThenBy(effect => effect.ZoneSize)
                .ThenBy(effect => effect.ZoneMinSize))
            {
                sb.Append(effect.RawEffectId).Append(',')
                    .Append(effect.Uid).Append(',')
                    .Append(effect.DiceNum).Append(',')
                    .Append(effect.DiceFace).Append(',')
                    .Append(effect.Value).Append(',')
                    .Append(effect.Modificator).Append(',')
                    .Append(effect.Duration).Append(',')
                    .Append(effect.Delay).Append(',')
                    .Append(effect.Hidden).Append(',')
                    .Append(effect.SpellId).Append(',')
                    .Append(effect.Order).Append(',')
                    .Append(effect.TargetMask).Append(',')
                    .Append(effect.ZoneShape).Append(',')
                    .Append(effect.ZoneSize).Append(',')
                    .Append(effect.ZoneMinSize).Append(',')
                    .Append(effect.EffectFix?.Id ?? 0).Append(';');
            }
        }

        private static void AddUnique<T>(ICollection<T> list, T value)
        {
            if (value == null)
                return;

            if (!list.Contains(value))
                list.Add(value);
        }

        private sealed class QueuedSpell
        {
            public QueuedSpell(int spellId, PlayableBreedEnum breed, bool isVariant, int? pairSpellId, int obtainLevel, int depth, string source)
            {
                SpellId = spellId;
                Breed = breed;
                IsVariant = isVariant;
                PairSpellId = pairSpellId;
                ObtainLevel = obtainLevel;
                Depth = depth;
                Source = source;
            }

            public int SpellId { get; }
            public PlayableBreedEnum Breed { get; }
            public bool IsVariant { get; }
            public int? PairSpellId { get; }
            public int ObtainLevel { get; }
            public int Depth { get; }
            public string Source { get; }
        }
    }
}

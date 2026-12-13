using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Checks the raw spell target masks and state rules before the planner
    /// trusts the flattened spell semantic.
    /// </summary>
    public sealed class AdventurerContractOutcomeEvaluator
    {
        private static readonly HashSet<int> s_verifiedSadidaWaterOffensiveSpellIds =
            new HashSet<int> { 13528, 13571, 14396, 13531 };

        private readonly object m_sync = new object();
        private readonly Dictionary<uint, SpellLevelMechanicalContract> m_contractsByLevelRowId =
            new Dictionary<uint, SpellLevelMechanicalContract>();
        private readonly AdventurerSpellInventoryBuilder m_builder = new AdventurerSpellInventoryBuilder();
        private readonly SpellApplicabilityEvaluator m_evaluator = new SpellApplicabilityEvaluator(false);
        private readonly SpellContractSuspectJournal m_suspectJournal = new SpellContractSuspectJournal();

        public static AdventurerContractOutcomeEvaluator Instance { get; } =
            new AdventurerContractOutcomeEvaluator();

        public void Evaluate(
            AdventurerCandidate candidate,
            PlayableBreedEnum breed,
            FightActor caster,
            FightActor target,
            Cell castCell)
        {
            if (candidate == null || candidate.ContractOutcome != null)
                return;

            if (candidate.Spell == null || caster == null || castCell == null)
                return;

            var contract = GetOrBuild(candidate.Spell, breed);
            if (contract == null)
                return;

            var offensive = candidate.IsDamage
                || (candidate.Semantic != null && candidate.Semantic.IsOffensive);
            var risk = SpellContractRiskAnalyzer.Analyze(
                contract,
                offensive,
                new SpellContractEvaluationContext
                {
                    Breed = breed.ToString(),
                    CasterId = caster.Id,
                    TargetId = target?.Id,
                    CellId = castCell.Id,
                    Context = "adventurer-candidate"
                });
            var verifiedSadidaWaterOffense = HasVerifiedSadidaWaterOffensiveOutcome(
                contract,
                breed,
                candidate.SpellId,
                target != null && target.Team != caster.Team);
            if (!risk.IsSafeForOffense && !verifiedSadidaWaterOffense)
            {
                m_suspectJournal.Append(risk.Suspects);
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    false,
                    "contract.offensive_risk:" + string.Join(",", risk.Suspects
                        .Select(suspect => suspect.Reason)
                        .Where(suspectReason => !string.IsNullOrWhiteSpace(suspectReason))
                        .Distinct()));
                return;
            }

            var result = m_evaluator.EvaluateApplicability(
                contract,
                caster,
                target,
                castCell,
                verifiedSadidaWaterOffense);
            if (result.IsLegal
                && !result.WouldHaveMeaningfulOutcome
                && HasMeaningfulImmediateCasterSubSpellOutcome(
                    contract,
                    breed,
                    caster,
                    target,
                    castCell))
            {
                // Effect_1019 immediately executes its resolved sub-spell on
                // the caster (see CastSpellEffect). The flattened root
                // contract only records SetupCreated, which is intentionally
                // inconclusive by itself. Resolve that executable edge one
                // level deeper so real caster state transitions such as
                // Ponction -> Le Fouet d'Osamodas are not discarded as a
                // generic "no meaningful outcome".
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "verified immediate caster sub-spell outcome");
                return;
            }
            if (result.IsLegal
                && EniripsaAdventurerPolicy.HasMeaningfulActorTargetedHeal(
                    candidate,
                    caster,
                    target))
            {
                // Mot de Jouvence and Fontaine de Jouvence carry their heal
                // through a summon-looking rider. The live target is the
                // wounded ally; the flattened root contract only exposes the
                // rider and would otherwise reject a legal emergency heal.
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "verified Eniripsa actor-targeted heal rider");
                return;
            }
            if (!result.WouldHaveMeaningfulOutcome
                && HasVerifiedXelorRootConsumerOutcome(
                    breed,
                    candidate.SpellId,
                    result.IsLegal,
                    target != null && target.Team != caster.Team,
                    target))
            {
                // The generic flattened contract cannot always see the
                // conditional branch unlocked by the live Telefrag state.
                // Cast legality/history was already checked by the planner;
                // for the three verified 2.73 root consumers, a live
                // Telefrag is the concrete outcome proof needed here.
                candidate.ContractOutcome = new AdventurerContractOutcome(
                    true,
                    "verified live Xelor Telefrag consumer");
                return;
            }
            if (HasRepelsToOutcome(contract, caster, castCell))
            {
                // Peur targets the empty destination cell. Effect_RepelsTo then
                // moves the fighter standing next to the caster in that
                // direction, so evaluating only the cast cell reports a false
                // empty-target rejection.
                return;
            }

            if (HasVerifiedCarryOrThrowOutcome(
                contract,
                caster.IsCarrying(),
                target != null))
            {
                // Karcham shares one spell level for two real modes. Its
                // authorized-state list describes the throw mode and would
                // otherwise reject the actor-target carry mode before the
                // effect predicates are checked.
                return;
            }

            if (candidate.SpellId == 3215 && target is SummonedTurret)
            {
                // Evolution uses Effect_TriggerBuff (792) to promote a turret.
                // The raw outcome table cannot observe that state transition,
                // while the Steamer advisor already selects only evolvable
                // owned turrets.
                return;
            }

            if (candidate.SpellId == 94 && target == caster)
            {
                // Contre casts its reflect sub-spell (5428) on the caster. The
                // raw outcome table only sees the CastAnotherSpell setup, but
                // the reflect buff is the real defensive payoff and the Xelor
                // policy already gates the cast on a live threat or missing
                // health.
                return;
            }

            if (candidate.SpellId == 12804
                && target == caster
                && (caster.HasState(498)
                    || (candidate.MechanicPayoffEvaluated
                        && candidate.MechanicPayoffScore > 0d
                        && candidate.FollowUpScore > 0d)))
            {
                // Bombance's Saoul -> Sobre branch refunds 1 AP. Its opening
                // Sobre -> Saoul branch is also meaningful when the Pandawa
                // controller supplied a projected follow-up payoff; the raw
                // contract cannot model that state-dependent damage sequence.
                return;
            }

            if (!candidate.IsDamage
                && target == null
                && castCell != null
                && HasCellActionOutcome(contract))
            {
                // Summons, portals, glyphs, traps and runes are placed on an
                // empty cell. The generic target-mask evaluator calls that
                // "empty_target", but the cell is precisely the action
                // target of the handler.
                return;
            }

            if (result.IsLegal
                && !result.WouldHaveMeaningfulOutcome
                && candidate.Semantic != null
                && candidate.Semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                // A trap has no immediate target outcome on its empty cast
                // cell. Its meaningful result is the setup it creates for a
                // later trigger.
                return;
            }

            if (result.IsLegal
                && !result.WouldHaveMeaningfulOutcome
                && HasPotentialRuntimeOnlyOutcome(contract, caster, target, castCell))
            {
                return;
            }

            var meaningful = result.IsLegal && result.WouldHaveMeaningfulOutcome;
            var reason = string.Join(",", result.RejectionReasons.Distinct());
            if (!meaningful && string.IsNullOrWhiteSpace(reason))
                reason = "contract.no_meaningful_outcome";
            candidate.ContractOutcome = new AdventurerContractOutcome(meaningful, reason);
        }

        internal static bool HasVerifiedXelorRootConsumerOutcome(
            PlayableBreedEnum breed,
            int spellId,
            bool applicabilityIsLegal,
            bool hasEnemyTarget,
            FightActor target)
        {
            return breed == PlayableBreedEnum.Xelor
                && applicabilityIsLegal
                && hasEnemyTarget
                && XelorTelefragTacticalRules.HasLiveRootConsumerOutcome(spellId, target);
        }

        public IReadOnlyCollection<AdventurerElement> GetApplicableDamageElements(
            Spell spell,
            PlayableBreedEnum breed,
            FightActor caster,
            FightActor target,
            Cell castCell)
        {
            if (spell == null
                || caster == null
                || target == null
                || castCell == null)
            {
                return new AdventurerElement[0];
            }

            var contract = GetOrBuild(spell, breed);
            if (contract == null)
                return new AdventurerElement[0];

            // A critical hit can use a different element from the normal hit
            // (Griffe Joueuse is Earth normally but Water on critical). A
            // dominant-element AI must be safe for both outcomes.
            return contract.NormalEffects.Concat(contract.CriticalEffects)
                .Where(effect => effect != null
                    && effect.ExpectedOutcomes.Any(outcome => outcome.Kind == OutcomeContractKind.Damage)
                    && m_evaluator.AppliesTo(effect, caster, target, castCell))
                .Select(effect => ToAdventurerElement(effect.EffectElement))
                .Where(element => element != AdventurerElement.Unknown)
                .Distinct()
                .ToArray();
        }

        private static AdventurerElement ToAdventurerElement(int effectElement)
        {
            switch (effectElement)
            {
                case 1:
                    return AdventurerElement.Earth;
                case 2:
                    return AdventurerElement.Fire;
                case 3:
                    return AdventurerElement.Water;
                case 4:
                    return AdventurerElement.Air;
                case 5:
                    return AdventurerElement.Neutral;
                default:
                    return AdventurerElement.Unknown;
            }
        }

        internal static bool HasRuntimeOnlyTargetPredicate(SpellLevelMechanicalContract contract)
        {
            return contract != null
                && contract.NormalEffects.Concat(contract.CriticalEffects)
                    .Any(effect => HasRuntimeOnlyTargetPredicate(effect?.TargetPredicate));
        }

        internal static bool IsImmediateCasterSubSpellEffect(SpellEffectContract effect)
        {
            return effect != null
                && effect.RawEffectId == (int)EffectsEnum.Effect_1019
                && effect.SubSpellId.HasValue
                && effect.SubSpellId.Value > 0;
        }

        private bool HasMeaningfulImmediateCasterSubSpellOutcome(
            SpellLevelMechanicalContract contract,
            PlayableBreedEnum breed,
            FightActor caster,
            FightActor target,
            Cell castCell)
        {
            if (contract == null
                || caster == null
                || caster.Cell == null
                || target == null
                || castCell == null)
            {
                return false;
            }

            foreach (var effect in contract.NormalEffects.Concat(contract.CriticalEffects)
                .Where(IsImmediateCasterSubSpellEffect)
                .Where(effect => m_evaluator.AppliesTo(effect, caster, target, castCell)))
            {
                var subSpellLevel = (short)Math.Max(1, effect.SubSpellLevel.GetValueOrDefault(1));
                var subSpell = new Spell(effect.SubSpellId.Value, subSpellLevel);
                var subContract = m_builder.BuildCurrentLevelContract(subSpell, breed);
                if (subContract == null)
                    continue;

                var subResult = m_evaluator.EvaluateApplicability(
                    subContract,
                    caster,
                    caster,
                    caster.Cell);
                if (subResult.IsLegal && subResult.WouldHaveMeaningfulOutcome)
                    return true;
            }

            return false;
        }

        public static bool HasVerifiedCarryOrThrowOutcome(
            SpellLevelMechanicalContract contract,
            bool casterIsCarrying,
            bool hasActorTarget)
        {
            if (contract == null)
                return false;

            var effects = contract.NormalEffects.Concat(contract.CriticalEffects)
                .Where(effect => effect != null)
                .ToArray();
            return casterIsCarrying
                ? effects.Any(effect => effect.RawEffectId == (int)EffectsEnum.Effect_Throw)
                : hasActorTarget
                    && effects.Any(effect => effect.RawEffectId == (int)EffectsEnum.Effect_Carry);
        }

        internal static bool HasVerifiedSadidaWaterOffensiveOutcome(
            SpellLevelMechanicalContract contract,
            PlayableBreedEnum breed,
            int spellId,
            bool hasEnemyTarget)
        {
            if (contract == null
                || breed != PlayableBreedEnum.Sadida
                || !hasEnemyTarget
                || !s_verifiedSadidaWaterOffensiveSpellIds.Contains(spellId))
            {
                return false;
            }

            return contract.NormalEffects.Concat(contract.CriticalEffects)
                .Any(effect => effect != null
                    && effect.EffectElement == 3
                    && effect.ExpectedOutcomes.Any(outcome => outcome != null
                        && outcome.Kind == OutcomeContractKind.Damage));
        }

        internal static bool CouldMatchWithRuntimeOnlyPredicate(
            TargetPredicateNode predicate,
            Func<TargetPredicateNode, bool> knownPredicateMatches)
        {
            if (predicate == null)
                return false;

            if (predicate.Kind == TargetPredicateKind.UnknownCriterion
                || predicate.Kind == TargetPredicateKind.JustSummoned)
            {
                return true;
            }

            if (predicate.Kind == TargetPredicateKind.And)
            {
                return predicate.Children.Count > 0
                    && predicate.Children.All(child =>
                        CouldMatchWithRuntimeOnlyPredicate(child, knownPredicateMatches));
            }

            if (predicate.Kind == TargetPredicateKind.Or)
            {
                return predicate.Children.Count > 0
                    && predicate.Children.Any(child =>
                        CouldMatchWithRuntimeOnlyPredicate(child, knownPredicateMatches));
            }

            return knownPredicateMatches != null && knownPredicateMatches(predicate);
        }

        private bool HasPotentialRuntimeOnlyOutcome(
            SpellLevelMechanicalContract contract,
            FightActor caster,
            FightActor target,
            Cell castCell)
        {
            return contract.NormalEffects.Concat(contract.CriticalEffects)
                .Any(effect => effect != null
                    && HasRuntimeOnlyTargetPredicate(effect.TargetPredicate)
                    && effect.ExpectedOutcomes.Any(outcome => IsMeaningful(outcome.Kind))
                    && CouldMatchWithRuntimeOnlyPredicate(
                        effect.TargetPredicate,
                        predicate => m_evaluator.AppliesTo(predicate, caster, target, castCell)));
        }

        private static bool IsMeaningful(OutcomeContractKind kind)
        {
            return kind == OutcomeContractKind.Damage
                || kind == OutcomeContractKind.EffectiveHeal
                || kind == OutcomeContractKind.EffectiveBuff
                || kind == OutcomeContractKind.EffectiveDebuff
                || kind == OutcomeContractKind.Movement
                || kind == OutcomeContractKind.SummonCreated
                || kind == OutcomeContractKind.SetupCreated
                // Portal neutralisation is a real removal on an occupied
                // portal cell. It has no damage/heal payload, but refusing it
                // here makes the common planner propose an action that the
                // executor then rejects as "no meaningful outcome".
                || kind == OutcomeContractKind.Removal;
        }

        private static bool HasCellActionOutcome(SpellLevelMechanicalContract contract)
        {
            var outcomes = contract?.NormalEffects
                .Concat(contract.CriticalEffects ?? Enumerable.Empty<SpellEffectContract>())
                .Where(effect => effect != null)
                .SelectMany(effect => effect.ExpectedOutcomes ?? Enumerable.Empty<OutcomeContract>())
                .Where(outcome => outcome != null)
                .Select(outcome => outcome.Kind)
                .ToList();
            return IsSafeCellActionOutcomeSet(outcomes);
        }

        internal static bool IsSafeCellActionOutcomeSet(IEnumerable<OutcomeContractKind> outcomes)
        {
            var kinds = outcomes?.ToList();
            if (kinds == null || kinds.Count == 0 || !kinds.Any(IsKnownCellActionOutcome))
                return false;

            return kinds.All(kind => IsKnownCellActionOutcome(kind)
                || kind == OutcomeContractKind.Unsupported
                || kind == OutcomeContractKind.Unresolved
                || kind == OutcomeContractKind.NoEffect);
        }

        private static bool IsKnownCellActionOutcome(OutcomeContractKind kind)
        {
            return kind == OutcomeContractKind.SetupCreated
                || kind == OutcomeContractKind.SummonCreated
                || kind == OutcomeContractKind.Movement
                || kind == OutcomeContractKind.Shield
                || kind == OutcomeContractKind.EffectiveBuff
                || kind == OutcomeContractKind.EffectiveDebuff
                || kind == OutcomeContractKind.Removal;
        }

        private static bool HasRepelsToOutcome(
            SpellLevelMechanicalContract contract,
            FightActor caster,
            Cell castCell)
        {
            if (contract == null
                || caster?.Fight == null
                || caster.Cell == null
                || castCell == null
                || !contract.NormalEffects.Concat(contract.CriticalEffects)
                    .Any(effect => effect != null && effect.RawEffectId == (int)EffectsEnum.Effect_RepelsTo))
            {
                return false;
            }

            var source = caster.Position.Point;
            var destination = new MapPoint(castCell);
            var orientation = source.OrientationTo(destination);
            var adjacent = source.GetCellInDirection(orientation, 1);
            if (adjacent == null)
                return false;

            var pushedActor = caster.Fight.GetFirstFighter<FightActor>(fighter =>
                fighter?.Cell != null && fighter.Cell.Id == adjacent.CellId);
            return pushedActor != null && pushedActor.CanBePushed();
        }

        private static bool HasRuntimeOnlyTargetPredicate(TargetPredicateNode predicate)
        {
            if (predicate == null)
                return false;

            if (predicate.Kind == TargetPredicateKind.UnknownCriterion
                || predicate.Kind == TargetPredicateKind.JustSummoned)
            {
                return true;
            }

            return predicate.Children.Any(HasRuntimeOnlyTargetPredicate);
        }

        private SpellLevelMechanicalContract GetOrBuild(Spell spell, PlayableBreedEnum breed)
        {
            var rowId = spell.CurrentSpellLevel.Id;
            lock (m_sync)
            {
                SpellLevelMechanicalContract contract;
                if (m_contractsByLevelRowId.TryGetValue(rowId, out contract))
                    return contract;

                contract = m_builder.BuildCurrentLevelContract(spell, breed);
                if (contract != null)
                    m_contractsByLevelRowId[rowId] = contract;
                return contract;
            }
        }
    }
}

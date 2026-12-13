using Stump.DofusProtocol.Enums;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using System.Collections.Generic;
using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SacrieurMechanicAdvisor : IBreedMechanicCandidateAdvisor
    {
        private const int MutilationSpellId = 12737;
        private const int PunishmentSpellId = 12741;
        private const int ChatimentDelayedHealSpellId = 16478;
        private static readonly int[] CoagulationStateIds = { 1229, 1230, 1231 };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Sacrieur;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            return false;
        }

        public BreedMechanicCandidateEvaluation EvaluateCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var actions = new AdventurerActions(ctx);
            var hasActiveMutilation = candidate?.SpellId == MutilationSpellId
                && ctx?.Fighter != null
                && actions.HasBuffFromSpell(ctx.Fighter, MutilationSpellId);
            return EvaluateCandidate(
                ctx,
                candidate,
                actions,
                hasActiveMutilation,
                candidate?.SpellId == MutilationSpellId && HasCoagulationState(ctx));
        }

        internal static bool HasCoagulationState(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && CoagulationStateIds.Any(stateId => ctx.Fighter.HasState(stateId));
        }

        internal static bool HasVerifiedMutilationOutcome(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return ctx?.Fighter != null
                && candidate != null
                && HasVerifiedMutilationOutcome(
                    candidate.SpellId,
                    ctx.Fighter,
                    candidate.Target,
                    candidate.Spell?.CurrentSpellLevel?.Effects);
        }

        internal static bool HasVerifiedMutilationOutcome(
            int spellId,
            FightActor caster,
            FightActor target,
            IEnumerable<EffectDice> rawEffects)
        {
            return spellId == MutilationSpellId
                && caster != null
                && target == caster
                && (rawEffects ?? Enumerable.Empty<EffectDice>())
                    .Any(effect => effect != null
                        && effect.EffectId == EffectsEnum.Effect_IncreaseDamage_138
                        && System.Math.Max(
                            effect.Value,
                            System.Math.Max(effect.DiceNum, effect.DiceFace)) > 0);
        }

        internal BreedMechanicCandidateEvaluation EvaluateCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions,
            bool hasActiveMutilation,
            bool hasCoagulationState = false)
        {
            if (candidate?.SpellId == PunishmentSpellId)
                return EvaluatePunishment(ctx, candidate);

            if (candidate?.SpellId == SacrieurTacticalRules.ChatimentSpellId)
                return EvaluateChatiment(ctx, candidate, actions);

            if (candidate?.SpellId == MutilationSpellId)
                return EvaluateMutilation(ctx, candidate, actions, hasActiveMutilation, hasCoagulationState);

            if (candidate != null
                && (candidate.SpellId == SacrieurTacticalRules.SacrificeSpellId
                    || candidate.SpellId == SacrieurTacticalRules.TranspositionSpellId
                        && IsAlly(ctx, candidate.Target)))
            {
                return EvaluateRescue(ctx, candidate);
            }

            if (candidate != null
                && (candidate.SpellId == SacrieurTacticalRules.AttractionSpellId
                    || candidate.SpellId == SacrieurTacticalRules.TranspositionSpellId))
            {
                return EvaluatePlacement(ctx, candidate, actions);
            }

            return BreedMechanicCandidateEvaluation.Accept(0d, "not a Sacrieur mechanic action");
        }

        private static BreedMechanicCandidateEvaluation EvaluatePlacement(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions)
        {
            if (ctx?.Fighter == null || candidate.Target == null || actions == null)
                return BreedMechanicCandidateEvaluation.Reject("placement tactical input missing");

            var opensImmediateHit = candidate.SpellId == SacrieurTacticalRules.AttractionSpellId
                ? OpensDominantHitAfterAttraction(ctx, candidate, actions)
                : OpensDominantHitAfterTransposition(ctx, candidate, actions);
            if (!SacrieurTacticalRules.ShouldUsePlacement(
                    candidate.SpellId,
                    LifeRatio(ctx.Fighter),
                    opensImmediateHit,
                    performsSafeRescue: false))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "placement does not open an immediate dominant hit or safe rescue");
            }

            candidate.FollowUpScore = System.Math.Max(
                candidate.FollowUpScore,
                EstimateBestDominantDamage(ctx, actions, ctx.Fighter.AP - candidate.ApCost));
            return BreedMechanicCandidateEvaluation.Accept(
                140d + candidate.FollowUpScore,
                "placement opens immediate dominant damage",
                false,
                AdventurerCandidatePriority.StrategicSetup);
        }

        private static BreedMechanicCandidateEvaluation EvaluateRescue(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null)
                return BreedMechanicCandidateEvaluation.Reject("rescue needs Sacrieur life data");

            var ally = SelectRescueAlly(ctx, candidate);
            if (ally == null)
                return BreedMechanicCandidateEvaluation.Reject("rescue has no critical ally in its effect");

            var projectedLife = ctx.Fighter.LifePoints;
            var projectedRatio = ctx.Fighter.MaxLifePoints > 0
                ? System.Math.Max(0d, projectedLife / (double)ctx.Fighter.MaxLifePoints)
                : 0d;
            var hasEnemyThreat = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive());
            if (!SacrieurTacticalRules.ShouldUseRescue(
                    candidate.SpellId,
                    LifeRatio(ally),
                    projectedRatio,
                    hasEnemyThreat))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "rescue would leave the Sacrieur unsafe or has no critical ally payoff");
            }

            var missingLife = System.Math.Max(0, ally.MaxLifePoints - ally.LifePoints);
            return BreedMechanicCandidateEvaluation.Accept(
                180d + missingLife * 0.2d,
                "safe rescue for a critical ally",
                false,
                AdventurerCandidatePriority.Emergency);
        }

        private static BreedMechanicCandidateEvaluation EvaluateMutilation(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions,
            bool hasActiveMutilation,
            bool hasCoagulationState)
        {
            if (ctx?.Fighter == null || actions == null)
                return BreedMechanicCandidateEvaluation.Reject("mutilation tactical input missing");

            var lifeRatio = LifeRatio(ctx.Fighter);
            if (hasActiveMutilation
                && SacrieurTacticalRules.ShouldRecastMutilationForShield(
                    lifeRatio,
                    hasActiveMutilation,
                    hasCoagulationState))
            {
                var missingLife = System.Math.Max(0, ctx.Fighter.MaxLifePoints - ctx.Fighter.LifePoints);
                var shieldPayoff = 90d + System.Math.Min(160d, missingLife * 0.15d);
                candidate.IsSetup = true;
                candidate.IsBuff = false;
                candidate.FollowUpScore = System.Math.Max(candidate.FollowUpScore, shieldPayoff);
                return BreedMechanicCandidateEvaluation.Accept(
                    shieldPayoff,
                    "mutilation recast converts the live charge into a shield",
                    false,
                    AdventurerCandidatePriority.StrategicSetup);
            }

            var remainingAp = System.Math.Max(0, ctx.Fighter.AP - candidate.ApCost);
            var followUpDamage = EstimateBestImmediateDominantDamage(ctx, actions, remainingAp, true);
            var bestSimpleDamage = EstimateBestImmediateDominantDamage(ctx, actions, ctx.Fighter.AP, true);
            var sequenceScore = followUpDamage + GetDamageBuffValue(
                candidate.Semantic,
                candidate.Spell?.CurrentSpellLevel?.Effects);
            if (!SacrieurTacticalRules.ShouldUseMutilation(
                    lifeRatio,
                    hasActiveMutilation,
                    followUpDamage > 0,
                    sequenceScore,
                    bestSimpleDamage))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "mutilation needs a safe immediate dominant follow-up better than direct damage");
            }

            candidate.FollowUpScore = followUpDamage;
            return BreedMechanicCandidateEvaluation.Accept(
                sequenceScore,
                "mutilation followed by immediate dominant damage",
                false,
                AdventurerCandidatePriority.StrategicSetup);
        }

        private static BreedMechanicCandidateEvaluation EvaluatePunishment(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx?.Fighter?.Stats?.Health == null || candidate.Target == null)
                return BreedMechanicCandidateEvaluation.Reject("punishment needs caster life and an enemy target");

            var effectPercent = candidate.Semantic?.Damages
                .Select(damage => System.Math.Max(damage.Min, damage.Max))
                .DefaultIfEmpty(0)
                .Max() ?? 0;
            var permanentDamages = ctx.Fighter.Stats.Health.PermanentDamages;
            var erodedDamage = permanentDamages * effectPercent / 100;
            candidate.EstimatedDamage = PunishmentDamageFormula.Calculate(
                effectPercent,
                ctx.Fighter.LifePoints,
                ctx.Fighter.MaxLifePoints,
                ctx.Fighter.Stats.Health.TotalMaxWithoutPermanentDamages) + erodedDamage;
            var lethal = candidate.Target.IsAlive()
                && candidate.EstimatedDamage >= candidate.Target.LifePoints;

            return BreedMechanicCandidateEvaluation.Accept(
                candidate.EstimatedDamage * 1.2d,
                "punishment uses the live Sacrieur life curve",
                lethal,
                lethal ? AdventurerCandidatePriority.Kill : AdventurerCandidatePriority.StrongImmediate);
        }

        private static BreedMechanicCandidateEvaluation EvaluateChatiment(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions)
        {
            if (ctx?.Fighter?.Stats?.Health == null)
                return BreedMechanicCandidateEvaluation.Reject("chatiment needs live Sacrieur life data");

            var vitalityCostPercent = GetVitalityCostPercent(candidate);
            if (HasVerifiedChatimentChain(ctx, candidate, vitalityCostPercent))
                return EvaluateLiveChatimentSetup(
                    ctx,
                    candidate,
                    actions,
                    vitalityCostPercent);

            if (vitalityCostPercent <= 0)
            {
                vitalityCostPercent = candidate.Semantic?.Debuffs
                    .Where(debuff => debuff != null && debuff.Type == DebuffType.Vitality)
                    .Select(debuff => debuff.Value)
                    .DefaultIfEmpty(0)
                    .Max() ?? 0;
            }

            var affected = candidate.AffectedTargets ?? new AdventurerSimulatedTarget[0];
            var affectedEnemyCount = candidate.AreaDamageEnemyCount > 0
                ? candidate.AreaDamageEnemyCount
                : affected.Count(target => target != null && target.EstimatedDamage > 0);
            var estimatedEnemyDamage = affected
                .Where(target => target != null)
                .Sum(target => System.Math.Max(0, target.EstimatedDamage));
            if (estimatedEnemyDamage <= 0d && candidate.EstimatedDamage > 0)
                estimatedEnemyDamage = candidate.EstimatedDamage;

            if (!SacrieurTacticalRules.ShouldUseChatiment(
                    ctx.Fighter.LifePoints,
                    ctx.Fighter.MaxLifePoints,
                    vitalityCostPercent,
                    affectedEnemyCount,
                    estimatedEnemyDamage))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "chatiment has no safe measured enemy payoff");
            }

            candidate.EstimatedDamage = System.Math.Max(
                candidate.EstimatedDamage,
                estimatedEnemyDamage);
            return BreedMechanicCandidateEvaluation.Accept(
                0d,
                "chatiment measured live-life damage with a safe vitality cost");
        }

        private static BreedMechanicCandidateEvaluation EvaluateLiveChatimentSetup(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions,
            int vitalityCostPercent)
        {
            if (candidate.Target != ctx.Fighter || actions == null)
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "chatiment setup requires the Sacrieur as its live target");
            }

            if (HasActiveChatimentSuffering(ctx))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "chatiment Souffrance is already active");
            }

            var projectedLifeRatio = SacrieurTacticalRules.ProjectedLifeRatioAfterVitalityCost(
                ctx.Fighter.LifePoints,
                ctx.Fighter.MaxLifePoints,
                vitalityCostPercent);
            var damageBonusPercent = GetChatimentDamageBonusPercent(
                candidate.Semantic,
                projectedLifeRatio);
            var remainingAp = System.Math.Max(0, ctx.Fighter.AP - candidate.ApCost);
            var followUpDamage = EstimateBestImmediateDominantDamage(
                ctx,
                actions,
                remainingAp,
                true);
            var bestSimpleDamage = EstimateBestImmediateDominantDamage(
                ctx,
                actions,
                ctx.Fighter.AP,
                true);

            if (!SacrieurTacticalRules.ShouldUseChatimentSetup(
                    ctx.Fighter.LifePoints,
                    ctx.Fighter.MaxLifePoints,
                    vitalityCostPercent,
                    damageBonusPercent,
                    followUpDamage,
                    bestSimpleDamage))
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "chatiment needs a safe Souffrance tier and a measured dominant follow-up");
            }

            candidate.IsSetup = true;
            candidate.IsHeal = false;
            candidate.IsBuff = false;
            candidate.FollowUpScore = followUpDamage;
            var sequenceScore = followUpDamage
                + followUpDamage * damageBonusPercent / 100d;
            return BreedMechanicCandidateEvaluation.Accept(
                sequenceScore,
                "chatiment trades live vitality for Souffrance "
                    + damageBonusPercent
                    + "% and an immediate dominant follow-up",
                false,
                AdventurerCandidatePriority.StrategicSetup);
        }

        private static bool HasActiveChatimentSuffering(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && Enumerable.Range(
                        SacrieurTacticalRules.ChatimentSufferingFirstStateId,
                        SacrieurTacticalRules.ChatimentSufferingTierCount)
                    .Any(ctx.Fighter.HasState);
        }

        private static int GetVitalityCostPercent(AdventurerCandidate candidate)
        {
            return candidate?.Spell
                ?.CurrentSpellLevel
                ?.Effects
                ?.Where(effect => effect != null
                    && effect.EffectId == EffectsEnum.Effect_SubVitalityPercent_1048)
                .Select(effect => System.Math.Max(
                    effect.Value,
                    System.Math.Max(effect.DiceNum, effect.DiceFace)))
                .DefaultIfEmpty(0)
                .Max() ?? 0;
        }

        internal static bool HasVerifiedChatimentChain(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            int vitalityCostPercent)
        {
            return ctx?.Fighter != null
                && candidate != null
                && candidate.SpellId == SacrieurTacticalRules.ChatimentSpellId
                && candidate.Target == ctx.Fighter
                && vitalityCostPercent > 0
                && candidate.Semantic != null
                && candidate.Semantic.HasCapability(SpellCapability.BuffsDamage)
                && candidate.Semantic.Specials.Any(special => special != null
                    && special.Type == SpecialType.TriggerBuff
                    && special.TriggerSpellId == SacrieurTacticalRules.ChatimentSufferingSpellId)
                && candidate.Semantic.Specials.Any(special => special != null
                    && special.Type == SpecialType.TriggerBuff
                    && special.TriggerSpellId == ChatimentDelayedHealSpellId);
        }

        internal static int GetChatimentDamageBonusPercent(
            SpellSemantic semantic,
            double projectedLifeRatio)
        {
            var suffering = semantic?.SubSpells
                .Where(subSpell => subSpell != null
                    && subSpell.SubSpellId == SacrieurTacticalRules.ChatimentSufferingSpellId)
                .Select(subSpell => subSpell.Spell)
                .FirstOrDefault(spell => spell != null);
            if (suffering == null)
                return 0;

            var tierSpellId = SacrieurTacticalRules.ChatimentSufferingFirstTierSpellId
                + SacrieurTacticalRules.GetChatimentSufferingTierIndex(projectedLifeRatio);
            var tier = suffering.SubSpells
                .Where(subSpell => subSpell != null && subSpell.SubSpellId == tierSpellId)
                .Select(subSpell => subSpell.Spell)
                .FirstOrDefault(spell => spell != null);
            return GetDamageBuffValue(tier);
        }

        internal static bool IsSafeSacrificeCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var target = candidate?.Target;
            if (ctx?.Fighter == null
                || ctx.Breed != PlayableBreedEnum.Sacrieur
                || target == null
                || target == ctx.Fighter
                || !target.IsAlive()
                || !(ctx.Allies ?? Enumerable.Empty<FightActor>()).Any(ally => ally == target))
            {
                return false;
            }

            return SacrieurTacticalRules.ShouldUseRescue(
                SacrieurTacticalRules.SacrificeSpellId,
                LifeRatio(target),
                LifeRatio(ctx.Fighter),
                (ctx.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy => enemy != null && enemy.IsAlive()));
        }

        private static FightActor SelectRescueAlly(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (IsAlly(ctx, candidate?.Target) && candidate.Target != ctx.Fighter)
                return candidate.Target;

            return null;
        }

        private static bool IsAlly(AdventurerContext ctx, FightActor actor)
        {
            return actor != null
                && (ctx?.Allies ?? Enumerable.Empty<FightActor>()).Any(ally => ally == actor);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : System.Math.Max(0d, System.Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }

        private static int EstimateBestImmediateDominantDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            int apBudget,
            bool allowMovement = false)
        {
            if (ctx?.Fighter == null || actions == null || apBudget <= 0)
                return 0;

            var dominantSpells = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var best = 0;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts == null
                    || !dominantSpells.Contains(facts.SpellId)
                    || facts.SpellId == MutilationSpellId
                    || facts.Semantic == null
                    || facts.Semantic.ApCost > apBudget
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                // The setup heuristic only needs to prove that the Sacrieur has a
                // real follow-up on its tactical focus target. Avoid asking the shared
                // nearest-enemy selector to rank incomplete snapshots without cells;
                // FindCastPlan still owns cast legality for the selected target.
                var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .ToArray();
                var tacticalTarget = ctx.Fighter.Cell != null && enemies.Any(enemy => enemy.Cell != null)
                    ? actions.SelectBestEnemy()
                    : enemies.FirstOrDefault();
                if (tacticalTarget != null)
                    enemies = new[] { tacticalTarget };

                foreach (var enemy in enemies)
                {
                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan == null || !allowMovement && plan.MovementCost != 0)
                        continue;

                    var resistanceTarget = enemy.Team != null ? enemy : null;
                    best = System.Math.Max(
                        best,
                        AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, resistanceTarget));
                }
            }

            return best;
        }

        private static int EstimateBestDominantDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            int apBudget)
        {
            if (ctx?.Fighter == null || actions == null || apBudget <= 0)
                return 0;

            var dominantSpells = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            return actions.GetKnownSpellFacts()
                .Where(facts => facts != null
                    && dominantSpells.Contains(facts.SpellId)
                    && facts.SpellId != MutilationSpellId
                    && facts.Semantic != null
                    && facts.Semantic.ApCost <= apBudget
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                .Select(facts => AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, null))
                .DefaultIfEmpty(0)
                .Max();
        }

        private static bool OpensDominantHitAfterAttraction(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions)
        {
            var remainingAp = ctx.Fighter.AP - candidate.ApCost;
            if (remainingAp <= 0
                || !IsEnemy(ctx, candidate.Target)
                || EstimateBestImmediateDominantDamage(ctx, actions, ctx.Fighter.AP) > 0)
            {
                return false;
            }

            var dominantSpells = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            if (ctx.Fighter.Team == null)
            {
                return actions.GetKnownSpellFacts().Any(facts =>
                {
                    if (!IsUsableDominantDamage(facts, dominantSpells, remainingAp))
                        return false;

                    var plan = actions.FindCastPlan(facts.SpellId, candidate.Target);
                    return plan != null && plan.MovementCost > 0;
                });
            }

            var projectedTargetCell = PreviewAttractionCell(ctx, candidate);
            return projectedTargetCell != null
                && actions.GetKnownSpellFacts().Any(facts =>
                    IsUsableDominantDamage(facts, dominantSpells, remainingAp)
                    && actions.CanCastOnCellFromCurrentCell(facts.SpellId, projectedTargetCell)
                    && !actions.WouldHitAlly(facts.SpellId, projectedTargetCell, ctx.Fighter.Cell));
        }

        private static bool OpensDominantHitAfterTransposition(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            AdventurerActions actions)
        {
            var remainingAp = ctx.Fighter.AP - candidate.ApCost;
            if (remainingAp <= 0
                || !IsEnemy(ctx, candidate.Target)
                || EstimateBestImmediateDominantDamage(ctx, actions, ctx.Fighter.AP) > 0)
            {
                return false;
            }

            var dominantSpells = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            return actions.GetKnownSpellFacts().Any(facts =>
                IsUsableDominantDamage(facts, dominantSpells, remainingAp)
                && actions.CanCastOnCellFromCell(
                    facts.SpellId,
                    candidate.Target.Cell,
                    ctx.Fighter.Cell));
        }

        private static bool IsUsableDominantDamage(
            AdventurerSpellFacts facts,
            ISet<int> dominantSpells,
            int apBudget)
        {
            return facts != null
                && dominantSpells.Contains(facts.SpellId)
                && facts.SpellId != MutilationSpellId
                && facts.Semantic != null
                && facts.Semantic.ApCost <= apBudget
                && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic);
        }

        private static Cell PreviewAttractionCell(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var target = candidate.Target;
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || target?.Cell == null
                || !target.CanBePushed())
            {
                return null;
            }

            var pullDistance = candidate.Semantic?.Movements
                .Where(movement => movement != null
                    && (movement.Type == MovementType.Pull || movement.Type == MovementType.Attract))
                .Select(movement => movement.Distance)
                .DefaultIfEmpty(0)
                .Max() ?? 0;
            if (pullDistance <= 0)
                return null;

            var current = target.Position.Point;
            var direction = current.OrientationTo(ctx.Fighter.Position.Point);
            for (var step = 0; step < pullDistance; step++)
            {
                var next = current.GetNearestCellInDirection(direction);
                if (next == null || next.CellId == ctx.Fighter.Cell.Id)
                    break;

                var nextCell = ctx.Fighter.Fight.Map.GetCell(next.CellId);
                if (nextCell == null || !ctx.Fighter.Fight.IsCellFree(nextCell))
                    break;

                current = next;
            }

            return ctx.Fighter.Fight.Map.GetCell(current.CellId);
        }

        private static bool IsEnemy(AdventurerContext ctx, FightActor actor)
        {
            return actor != null
                && (ctx?.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy => enemy == actor);
        }

        private static int GetDamageBuffValue(SpellSemantic semantic)
        {
            if (semantic == null)
                return 0;

            var value = semantic.Buffs
                .Where(buff => buff != null
                    && (buff.Type == BuffType.Damage || buff.Type == BuffType.DamagePercent))
                .Sum(buff => System.Math.Max(0, buff.Value));
            return value + semantic.SubSpells
                .Where(subSpell => subSpell?.Spell != null)
                .Sum(subSpell => GetDamageBuffValue(subSpell.Spell));
        }

        internal static int GetDamageBuffValue(
            SpellSemantic semantic,
            IEnumerable<EffectDice> rawEffects)
        {
            var semanticValue = GetDamageBuffValue(semantic);
            var rawValue = (rawEffects ?? Enumerable.Empty<EffectDice>())
                .Where(effect => effect != null
                    && (effect.EffectId == EffectsEnum.Effect_IncreaseDamage_138
                        || effect.EffectId == EffectsEnum.Effect_AddDamageBonus
                        || effect.EffectId == EffectsEnum.Effect_AddDamageBonus_121
                        || effect.EffectId == EffectsEnum.Effect_AddDamageBonusPercent))
                .Sum(effect => System.Math.Max(
                    effect.Value,
                    System.Math.Max(effect.DiceNum, effect.DiceFace)));

            return semanticValue + rawValue;
        }
    }
}

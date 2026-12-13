using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Buffs.Customs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    internal enum SramCombatPhase
    {
        Direct,
        Preparation
    }

    internal sealed class SramPhaseSnapshot
    {
        public int Round { get; set; }
        public double TargetId { get; set; }
        public int TargetLife { get; set; }
        public bool IsInvisible { get; set; }
        public int InvisibilityRemainingTurns { get; set; }
        public bool InvisibilityAvailable { get; set; }
        public bool EnemyAdjacent { get; set; }
        public bool HasConcreteSetup { get; set; }
        public int DirectOneTurnDamage { get; set; }
        public int DirectTwoTurnDamage { get; set; }
        public int SetupTwoTurnDamage { get; set; }
    }

    internal sealed class SramPhaseState
    {
        public const string FightStateKey = "sram-combat-phase";

        public SramCombatPhase Phase { get; set; } = SramCombatPhase.Direct;
        public double TargetId { get; set; }
        public string Reason { get; set; } = "direct_default";
        public int InvisibilityRemainingTurns { get; set; }
        public int DirectOneTurnDamage { get; set; }
        public int DirectTwoTurnDamage { get; set; }
        public int SetupTwoTurnDamage { get; set; }

        public void CopyFrom(SramPhaseState other)
        {
            if (other == null)
                return;

            Phase = other.Phase;
            TargetId = other.TargetId;
            Reason = other.Reason;
            InvisibilityRemainingTurns = other.InvisibilityRemainingTurns;
            DirectOneTurnDamage = other.DirectOneTurnDamage;
            DirectTwoTurnDamage = other.DirectTwoTurnDamage;
            SetupTwoTurnDamage = other.SetupTwoTurnDamage;
        }
    }

    internal static class SramPhaseController
    {
        private const int Invisibility = 12913;

        public static SramPhaseState PrepareTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Brain == null || ctx.Fighter == null || actions == null)
                return new SramPhaseState();

            var state = ctx.Brain.GetOrCreateFightState(
                SramPhaseState.FightStateKey,
                () => new SramPhaseState());
            var decision = Decide(state, BuildSnapshot(ctx, actions));
            state.CopyFrom(decision);

            ctx.Trace.Info(
                "SramPhase",
                $"phase={state.Phase.ToString().ToUpperInvariant()} reason={state.Reason} " +
                $"invisibilityRemaining={state.InvisibilityRemainingTurns} " +
                $"direct1T={state.DirectOneTurnDamage} direct2T={state.DirectTwoTurnDamage} " +
                $"setup2T={state.SetupTwoTurnDamage}");
            return state;
        }

        public static SramCombatPhase GetPhase(AdventurerContext ctx)
        {
            if (ctx?.Brain == null)
                return SramCombatPhase.Direct;

            return ctx.Brain.GetOrCreateFightState(
                SramPhaseState.FightStateKey,
                () => new SramPhaseState()).Phase;
        }

        public static bool AllowsDirectDamage(
            AdventurerContext ctx,
            int targetLife,
            int estimatedDamage)
        {
            return AllowsDirectDamage(GetPhase(ctx), targetLife, estimatedDamage);
        }

        internal static bool AllowsDirectDamage(
            SramCombatPhase phase,
            int targetLife,
            int estimatedDamage)
        {
            return targetLife > 0 && estimatedDamage >= targetLife
                || phase == SramCombatPhase.Direct;
        }

        internal static SramPhaseState Decide(
            SramPhaseState current,
            SramPhaseSnapshot snapshot)
        {
            snapshot = snapshot ?? new SramPhaseSnapshot();
            var next = new SramPhaseState
            {
                TargetId = snapshot.TargetId,
                InvisibilityRemainingTurns = snapshot.InvisibilityRemainingTurns,
                DirectOneTurnDamage = snapshot.DirectOneTurnDamage,
                DirectTwoTurnDamage = snapshot.DirectTwoTurnDamage,
                SetupTwoTurnDamage = snapshot.SetupTwoTurnDamage
            };

            if (snapshot.TargetLife > 0
                && snapshot.DirectOneTurnDamage >= snapshot.TargetLife)
            {
                next.Phase = SramCombatPhase.Direct;
                next.Reason = "direct_lethal";
                return next;
            }

            if (snapshot.IsInvisible)
            {
                if (snapshot.InvisibilityRemainingTurns > 1)
                {
                    next.Phase = SramCombatPhase.Preparation;
                    next.Reason = "invisible_preparation";
                    return next;
                }

                next.Phase = SramCombatPhase.Direct;
                next.Reason = "last_invisible_turn";
                return next;
            }

            if (snapshot.InvisibilityAvailable)
            {
                // The invisibility cycle is a value decision, not a reflex:
                // hiding is only worth it when the two-turn trap/poison setup
                // projects at least as much damage as two direct turns. When
                // both estimates are zero (unknown kit) the legacy cycle
                // start still applies so a new Sram keeps its cycle.
                if (snapshot.SetupTwoTurnDamage >= snapshot.DirectTwoTurnDamage)
                {
                    next.Phase = SramCombatPhase.Preparation;
                    next.Reason = "start_invisibility_cycle";
                    return next;
                }

                next.Phase = SramCombatPhase.Direct;
                next.Reason = "setup_not_worth_two_direct_turns";
                return next;
            }

            next.Phase = SramCombatPhase.Direct;
            next.Reason = "invisibility_cooldown";
            return next;
        }

        private static SramPhaseSnapshot BuildSnapshot(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var fighter = ctx.Fighter;
            var target = actions.SelectBestEnemy();
            var directOneTurn = EstimateBestDirectTurn(ctx, actions, target);
            var invisibilityRemainingTurns = fighter
                .GetBuffs(entry => entry is InvisibilityBuff)
                .Select(entry => Math.Max(0, (int)entry.Duration))
                .DefaultIfEmpty(0)
                .Max();

            return new SramPhaseSnapshot
            {
                Round = fighter.Fight?.TimeLine?.RoundNumber ?? 0,
                TargetId = target?.Id ?? 0d,
                TargetLife = target?.LifePoints ?? 0,
                IsInvisible = fighter.VisibleState == GameActionFightInvisibilityStateEnum.INVISIBLE,
                InvisibilityRemainingTurns = invisibilityRemainingTurns,
                InvisibilityAvailable = IsInvisibilityAvailable(fighter),
                DirectOneTurnDamage = directOneTurn,
                DirectTwoTurnDamage = directOneTurn * 2,
                SetupTwoTurnDamage = EstimateBestSetupTwoTurn(ctx, actions, target)
            };
        }

        private static int EstimateBestDirectTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || target == null)
                return 0;

            var ap = Math.Max(0, ctx.Fighter.AP);
            return actions.GetKnownSpellFacts()
                .Where(fact => fact?.Spell?.CurrentSpellLevel != null
                    && IsDirectDamage(fact.Semantic)
                    && !SramAdventurerPolicy.IsPoisonSpell(fact.SpellId)
                    && actions.FindCastPlan(fact.SpellId, target) != null)
                .Select(fact =>
                {
                    var cost = Math.Max(1, (int)fact.Spell.CurrentSpellLevel.ApCost);
                    var damage = Math.Max(
                        0,
                        AdventurerDamageEstimator.Estimate(
                            fact.Semantic,
                            ctx.Fighter,
                            target));
                    return damage * EstimateCastCount(
                        fact.Semantic,
                        ap,
                        cost,
                        usePerTargetLimit: true);
                })
                .DefaultIfEmpty(0)
                .Max();
        }

        private static int EstimateBestSetupTwoTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || target == null)
                return 0;

            var ap = Math.Max(0, ctx.Fighter.AP);
            var invisibilityCost = ctx.Fighter.GetSpell(Invisibility)?.CurrentSpellLevel != null
                ? (int)ctx.Fighter.GetSpell(Invisibility).CurrentSpellLevel.ApCost
                : ap;
            var setupTurnAp = Math.Max(0, ap - invisibilityCost);
            var best = 0;
            foreach (var fact in actions.GetKnownSpellFacts()
                .Where(fact => fact?.Spell?.CurrentSpellLevel != null
                    && fact.Semantic != null))
            {
                var directDamage = Math.Max(
                    0,
                    AdventurerDamageEstimator.Estimate(
                        fact.Semantic,
                        ctx.Fighter,
                        target));
                var cost = Math.Max(1, (int)fact.Spell.CurrentSpellLevel.ApCost);
                if (SramAdventurerPolicy.IsPoisonSpell(fact.SpellId))
                {
                    if (ctx.DominantElement == AdventurerElement.Air
                        && actions.FindCastPlan(fact.SpellId, target) != null)
                    {
                        var casts = EstimateCastCount(
                                fact.Semantic,
                                setupTurnAp,
                                cost,
                                usePerTargetLimit: true)
                            + EstimateCastCount(
                                fact.Semantic,
                                ap,
                                cost,
                                usePerTargetLimit: true);
                        best = Math.Max(best, directDamage * casts);
                    }
                    continue;
                }

                if (!fact.Semantic.HasCapability(SpellCapability.PlacesTrap)
                    || !SramAdventurerPolicy.IsTrapAllowed(ctx, fact.SpellId))
                {
                    continue;
                }

                var hasReachableTrap = SramAdventurerPolicy.HasReachableTrapSetup(
                    ctx,
                    actions,
                    fact.SpellId,
                    fact.Semantic);
                if (hasReachableTrap)
                {
                    var trapDamage = ResolveSetupDamage(
                        fact.Semantic,
                        (spellId, spellLevel) => EstimateTriggeredSpellDamage(
                            spellId,
                            spellLevel,
                            ctx.Fighter,
                            target));
                    var casts = EstimateCastCount(
                            fact.Semantic,
                            setupTurnAp,
                            cost,
                            usePerTargetLimit: false)
                        + EstimateCastCount(
                            fact.Semantic,
                            ap,
                            cost,
                            usePerTargetLimit: false);
                    best = Math.Max(best, trapDamage * casts);
                }
            }

            return best;
        }

        internal static int ResolveSetupDamage(
            SpellSemantic placementSemantic,
            Func<int, int, int> triggeredSpellDamageResolver)
        {
            if (placementSemantic == null)
                return 0;

            var triggeredDamage = triggeredSpellDamageResolver == null
                ? 0
                : placementSemantic.Specials
                    .Where(effect => effect != null
                        && effect.Type == SpecialType.Trap
                        && effect.TriggerSpellId > 0)
                    .Select(effect => Math.Max(
                        0,
                        triggeredSpellDamageResolver(
                            effect.TriggerSpellId,
                            Math.Max(1, effect.TriggerSpellLevel))))
                    .DefaultIfEmpty(0)
                    .Max();
            return Math.Max(placementSemantic.TotalAverageDamage, triggeredDamage);
        }

        private static int EstimateTriggeredSpellDamage(
            int spellId,
            int spellLevel,
            FightActor caster,
            FightActor target)
        {
            try
            {
                var triggeredSpell = new Spell(spellId, (short)Math.Max(1, spellLevel));
                return AdventurerDamageEstimator.Estimate(
                    SpellSemanticCache.Get(triggeredSpell),
                    caster,
                    target);
            }
            catch
            {
                return 0;
            }
        }

        private static int EstimateCastCount(
            SpellSemantic semantic,
            int availableAp,
            int apCost,
            bool usePerTargetLimit)
        {
            var count = Math.Max(0, availableAp) / Math.Max(1, apCost);
            if (semantic?.MaxCastPerTurn > 0)
                count = Math.Min(count, semantic.MaxCastPerTurn);
            if (usePerTargetLimit && semantic?.MaxCastPerTarget > 0)
                count = Math.Min(count, semantic.MaxCastPerTarget);
            return count;
        }

        private static bool IsInvisibilityAvailable(CompanionActor fighter)
        {
            var spell = fighter?.GetSpell(Invisibility);
            if (spell?.CurrentSpellLevel == null || spell.CurrentSpellLevel.ApCost > fighter.AP)
                return false;

            return fighter.SpellHistory == null
                || fighter.SpellHistory.CanCastSpell(
                    spell.CurrentSpellLevel,
                    fighter.Cell);
        }

        private static bool IsDirectDamage(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.TotalAverageDamage > 0
                && !semantic.HasCapability(SpellCapability.PlacesTrap)
                && !semantic.HasCapability(SpellCapability.CreatesDouble)
                && !semantic.HasCapability(SpellCapability.SummonsCreature);
        }
    }
}

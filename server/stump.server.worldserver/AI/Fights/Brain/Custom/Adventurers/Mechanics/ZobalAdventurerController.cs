using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class ZobalAdventurerController
    {
        private const int MasqueDeLIntrepide = 13386;
        private const int MasqueDeLInfatigable = 13409;
        private const int MasqueDuPleutre = 13387;
        private const int MasqueDuCouard = 13406;
        private const int MasqueDuPsychopathe = 13388;
        private const int MasqueDeLHysterique = 13414;
        private const int Martelo = 13389;
        private const int Retention = 13390;
        private const int Appeau = 13408;
        private const int DistanceSpell = 13392;
        private const int Furia = 13394;
        private const int Boliche = 13396;
        private const int Plastron = 13397;
        private const int Tortoruga = 13398;
        private const int Transe = 13399;
        private const int Reuche = 13400;
        private const int Debandade = 13401;
        private const int Picada = 13405;
        // Grimace (13424) is the base profile of the Diffraction pair; 13385
        // is the alternate variant, never learned by a companion.
        private const int Diffraction = 13424;
        private const int Scudo = 13412;
        private const int Catalepsie = 13420;
        private const int Carnavalo = 18651;

        private static readonly int[] EarthDamage = { Furia, Martelo, 13393, Catalepsie, Carnavalo };
        private static readonly int[] FireDamage = { 13391, 13421, 13423, 13425, Carnavalo };
        private static readonly int[] WaterDamage = { Boliche, DistanceSpell, 13419, 13422, Carnavalo };
        private static readonly int[] AirDamage = { Picada, 13395, Retention, 13415, 13407, Carnavalo };

        public void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return;

            ctx.Trace.Info("Zobal", "controller=mask-aware tactical turn");

            var target = actions.SelectBestEnemy();
            if (target == null)
            {
                actions.EndTurnSafe();
                return;
            }

            if (TryOpenPlastron(ctx, actions))
                ctx.Refresh();

            if (TryEmergencyShield(ctx, actions))
                ctx.Refresh();

            var changedMaskThisTurn = false;
            var progressFallbackAttempted = false;
            for (var attempt = 0; attempt < 8 && ctx.Fighter != null && ctx.Fighter.AP > 0; attempt++)
            {
                target = actions.SelectBestEnemy() ?? target;

                var surrounded = IsSurrounded(ctx);
                if (surrounded || IsTackled(ctx))
                {
                    if (TryEmergencyShield(ctx, actions))
                    {
                        ctx.Refresh();
                        break;
                    }

                    if (TryFlee(ctx, actions))
                    {
                        ctx.Refresh();
                        // Intent collection does not apply the mask or the
                        // escape spell immediately.  Do not keep looping and
                        // proposing the same flee intent eight times; the
                        // common planner must still receive the attack
                        // opportunity for the current state.
                        if (actions.IsCollectingIntents)
                            break;
                        continue;
                    }

                    ctx.Trace.Info("Zobal", "flee unavailable, continuing with attack fallback");
                }

                // The opening shield/mask is already handled above.  Try the
                // dominant hit before spending the rest of the turn on a
                // summon/control semantic action (for example Grimace).
                // Otherwise a legal Retention/Martelo window could be lost
                // just because the utility planner ranked the summon first.
                if (TryAttack(ctx, actions, target, true, ref changedMaskThisTurn))
                {
                    ctx.Refresh();
                    // During intent collection one proposal is enough. The
                    // mask/attack search is expensive and repeating it eight
                    // times only creates duplicate candidates before the
                    // common planner has seen the state.
                    if (actions.IsCollectingIntents)
                        break;
                    if (!ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive()))
                        break;
                    continue;
                }

                // The mask-aware selector can reject a spell after the live
                // state changed (for example a mask cooldown/history race).
                // Reuse the same legal dominant-damage fallback as the
                // generic planner before spending AP on another shield or
                // utility action.  A direct Martelo/Furia window must never be
                // lost just because the mask decision was stale.
                if (actions.TryCastFirstLegalDamage("zobal direct damage fallback"))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    if (!ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive()))
                        break;
                    continue;
                }

                if (AdventurerSemanticActionExecutor.TryExecute(
                    ctx,
                    actions,
                    AdventurerCombatRole.Tank,
                    "zobal semantic main action",
                    candidate => !IsOwnedMechanicSpell(candidate.SpellId)
                        && ZobalTacticalRules.ShouldAllowSemanticAction(
                            AdventurerActions.IsDirectOffensiveSpell(candidate.SpellId, candidate.Semantic),
                            ZobalTacticalRules.IsAutomaticUtilityAllowed(candidate.SpellId))))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (TryAttack(ctx, actions, target, true, ref changedMaskThisTurn))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    if (!ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive()))
                        break;
                    continue;
                }

                if (TryProgressTowardAttack(ctx, actions, target))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (TryEmergencyShield(ctx, actions))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                break;
            }

            if (ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && AdventurerSemanticActionExecutor.TryExecute(
                    ctx,
                    actions,
                    AdventurerCombatRole.Tank,
                    "zobal semantic residual action",
                    candidate => !IsOwnedMechanicSpell(candidate.SpellId)
                        && ZobalTacticalRules.ShouldAllowSemanticAction(
                            AdventurerActions.IsDirectOffensiveSpell(candidate.SpellId, candidate.Semantic),
                            ZobalTacticalRules.IsAutomaticUtilityAllowed(candidate.SpellId))))
            {
                ctx.Refresh();
            }

            if (ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && IsSurrounded(ctx)
                && TryFlee(ctx, actions))
            {
                ctx.Refresh();
            }

            if (ctx.Fighter != null
                && ZobalTacticalRules.ShouldUseProgressFallback(
                    ctx.Trace?.HasMarker(AdventurerDecisionMarker.ActionSucceeded) == true,
                    ctx.Trace?.HasMovementAwaitingAction == true,
                    ctx.Fighter.AP,
                    ctx.Fighter.MP,
                    progressFallbackAttempted)
                && !(actions.IsCollectingIntents && changedMaskThisTurn)
                && TryProgressFallback(ctx, actions, target, ref progressFallbackAttempted))
            {
                ctx.Refresh();
            }
        }

        private static bool TryOpenPlastron(AdventurerContext ctx, AdventurerActions actions)
        {
            var round = ctx.Fighter.Fight?.TimeLine?.RoundNumber ?? 0;
            var nearbyAllies = ctx.Allies
                .Where(IsRealAlly(ctx.Fighter))
                .Count(ally => DistanceBetween(ctx.Fighter, ally) <= 2);

            if (!ZobalTacticalRules.ShouldOpenPlastron(round, nearbyAllies)
                || !actions.IsSpellKnown(Plastron))
            {
                return false;
            }

            if (!EnsureMask(ctx, actions, MasqueDeLIntrepide))
                return false;

            ctx.Refresh();
            // The shield is useful, but the common planner must still prefer
            // the mask that unlocks a real hit when one is available.
            return actions.TryCastSelfBuff(Plastron, "opening group shield", 40d);
        }

        private static bool TryEmergencyShield(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            var allies = ctx.Allies
                .Where(IsRealAlly(ctx.Fighter))
                .ToList();
            var lowAllies = allies
                .Where(ally => ZobalTacticalRules.ShouldUseTargetShield(LifeRatio(ally)))
                .OrderBy(LifeRatio)
                .ThenBy(ally => ally.Id)
                .ToList();

            var diffraction = EvaluateDiffractionProtection(ctx, actions);
            if (diffraction.Accepted
                && CanUseProtectionWithMask(
                    ctx,
                    actions,
                    ctx.Fighter,
                    Diffraction,
                    MasqueDeLIntrepide)
                && TryProvenProtectionWithMask(
                    ctx,
                    actions,
                    ctx.Fighter,
                    Diffraction,
                    MasqueDeLIntrepide,
                    diffraction))
            {
                return true;
            }

            var target = lowAllies.FirstOrDefault();
            if (target != null)
            {
                var saferRoutes = new[]
                {
                    new { SpellId = Tortoruga, MaskId = MasqueDuPleutre },
                    new { SpellId = Scudo, MaskId = MasqueDeLIntrepide }
                }
                    .Where(route => CanUseProtectionWithMask(
                        ctx,
                        actions,
                        target,
                        route.SpellId,
                        route.MaskId))
                    .ToArray();

                if (saferRoutes.Length > 0)
                {
                    foreach (var route in saferRoutes)
                    {
                        if (TryShieldWithMask(
                            ctx,
                            actions,
                            target,
                            route.SpellId,
                            route.MaskId))
                        {
                            return true;
                        }
                    }

                    // A safer shield was proven castable from this state. Do
                    // not fall through to Transe after a stale runtime refusal.
                    return false;
                }

                var transe = EvaluateTranseProtection(
                    ctx,
                    target,
                    hasActuallyCastableAlternative: false);
                if (transe.Accepted
                    && CanUseProtectionWithMask(
                        ctx,
                        actions,
                        target,
                        Transe,
                        MasqueDuPsychopathe)
                    && TryProvenProtectionWithMask(
                        ctx,
                        actions,
                        target,
                        Transe,
                        MasqueDuPsychopathe,
                        transe))
                {
                        return true;
                }
            }

            return false;
        }

        internal static ZobalProtectionEvaluation EvaluateTranseProtection(
            AdventurerContext ctx,
            FightActor target,
            bool hasActuallyCastableAlternative)
        {
            var fighter = ctx?.Fighter;
            var vitalityCostPercent = GetSpellEffectValue(
                fighter,
                Transe,
                EffectsEnum.Effect_SubVitalityPercent_1048);
            var nearbyCasterEnemies = CountNearbyEnemies(ctx, fighter, 3);
            var targetNearbyEnemies = CountNearbyEnemies(ctx, target, 3);
            var targetLifeRatio = LifeRatio(target);

            return ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Transe,
                    HasActorTarget = target != null,
                    TargetIsCaster = target != null && target == fighter,
                    TargetIsAlly = target != null
                        && fighter != null
                        && target.Team == fighter.Team,
                    TargetThreatened = target != null
                        && (targetLifeRatio <= 0.25d || targetNearbyEnemies > 0),
                    CasterLifeCostDangerous = fighter == null
                        || ZobalTacticalEvaluator.IsTranseLifeCostDangerous(
                            fighter.LifePoints,
                            fighter.MaxLifePoints,
                            vitalityCostPercent,
                            nearbyCasterEnemies),
                    HasActuallyCastableAlternative = hasActuallyCastableAlternative,
                    AlliedProtectionValue = GetShieldValuePerTarget(fighter, Transe)
                });
        }

        private static ZobalProtectionEvaluation EvaluateDiffractionProtection(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null || actions == null || !actions.IsSpellKnown(Diffraction))
            {
                return ZobalTacticalEvaluator.Evaluate(
                    new ZobalProtectionIntent
                    {
                        Kind = ZobalProtectionKind.Diffraction
                    });
            }

            var shieldValue = GetShieldValuePerTarget(fighter, Diffraction);
            var alliedValue = new[] { fighter }
                .Concat(ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive())
                .GroupBy(ally => ally.Id)
                .Select(group => group.First())
                .Sum(ally => shieldValue * (ally is SummonedMonster ? 0.5d : 1d));
            var enemyValue = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive())
                .GroupBy(enemy => enemy.Id)
                .Select(group => group.First())
                .Sum(enemy => shieldValue);
            var bestSimpleAction = actions.FindBestLegalDirectDamageOpportunity();

            return ZobalTacticalEvaluator.Evaluate(
                new ZobalProtectionIntent
                {
                    Kind = ZobalProtectionKind.Diffraction,
                    AlliedProtectionValue = alliedValue,
                    EnemyProtectionValue = enemyValue,
                    BestSimpleActionValue = bestSimpleAction?.EstimatedDamage ?? 0d
                });
        }

        private static bool CanUseProtectionWithMask(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int spellId,
            int maskId)
        {
            if (ctx?.Fighter == null
                || actions == null
                || target == null
                || !actions.IsSpellKnown(spellId))
            {
                return false;
            }

            var maskState = MaskState(maskId);
            if (actions.HasState(ctx.Fighter, maskState))
                return actions.FindCastPlan(spellId, target) != null;

            if (!actions.IsSpellKnown(maskId)
                || !actions.CanCastByHistory(maskId, ctx.Fighter.Cell)
                || ctx.Fighter.AP < GetSpellApCost(ctx.Fighter, maskId)
                    + GetSpellApCost(ctx.Fighter, spellId))
            {
                return false;
            }

            return actions.FindCastPlanAfterState(spellId, target, maskState) != null;
        }

        private static bool TryShieldWithMask(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int spellId,
            int maskId)
        {
            var hadRequiredMask = actions.HasState(ctx.Fighter, MaskState(maskId));
            if (!EnsureMask(ctx, actions, maskId))
                return false;
            if (actions.IsCollectingIntents && !hadRequiredMask)
                return true;

            ctx.Refresh();
            return AdventurerMechanicExecution.TryExecuteSpell(
                actions,
                spellId,
                target,
                "safer ally shield before Transe");
        }

        private static bool TryProvenProtectionWithMask(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int spellId,
            int maskId,
            ZobalProtectionEvaluation evaluation)
        {
            var hadRequiredMask = actions.HasState(ctx.Fighter, MaskState(maskId));
            if (!EnsureMask(ctx, actions, maskId))
                return false;
            if (actions.IsCollectingIntents && !hadRequiredMask)
                return true;

            ctx.Refresh();
            var plan = actions.FindCastPlan(spellId, target);
            if (plan == null)
                return false;

            var candidate = AdventurerMechanicExecution.ToCandidate(
                actions,
                plan,
                target,
                evaluation.Reason);
            candidate.IsBuff = true;
            candidate.TargetsCaster = target == ctx.Fighter;
            candidate.TargetId = target?.Id ?? 0d;
            ZobalProtectionCandidateAdapter.Apply(candidate, evaluation);
            return actions.Execute(candidate);
        }

        private static int GetSpellApCost(FightActor fighter, int spellId)
        {
            return fighter?.GetSpell(spellId)?.CurrentSpellLevel != null
                ? (int)fighter.GetSpell(spellId).CurrentSpellLevel.ApCost
                : int.MaxValue / 4;
        }

        private static int GetSpellEffectValue(
            FightActor fighter,
            int spellId,
            EffectsEnum effectId)
        {
            return fighter?.GetSpell(spellId)?.CurrentSpellLevel?.Effects
                ?.Where(effect => effect != null && effect.EffectId == effectId)
                .Select(effect => Math.Max(
                    effect.Value,
                    Math.Max(effect.DiceNum, effect.DiceFace)))
                .DefaultIfEmpty(0)
                .Max() ?? 0;
        }

        private static double GetShieldValuePerTarget(
            FightActor fighter,
            int spellId)
        {
            var levelPercent = GetSpellEffectValue(
                fighter,
                spellId,
                EffectsEnum.Effect_AddShieldLevelPercent);
            return fighter == null
                ? 0d
                : fighter.Level * levelPercent / 100d;
        }

        private static int CountNearbyEnemies(
            AdventurerContext ctx,
            FightActor actor,
            int distance)
        {
            if (ctx?.Enemies == null || actor?.Cell == null)
                return 0;

            return ctx.Enemies.Count(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && DistanceBetween(actor, enemy) <= distance);
        }

        private static bool TryAttack(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            bool allowMove,
            ref bool changedMaskThisTurn)
        {
            var spells = GetDamageSpells(ctx);
            if (!spells.Any(spellId => actions.IsSpellKnown(spellId)
                && AdventurerActions.IsDirectOffensiveSpell(ctx.Fighter.GetSpell(spellId))))
            {
                ctx.Trace.Info("Zobal", "no known dominant damage spell");
                return false;
            }

            var activeMask = GetMaskOrder(ctx.DominantElement)
                .FirstOrDefault(mask => actions.HasState(ctx.Fighter, MaskState(mask)));

            // A lethal hit is the only normal exception to the Zobal rule:
            // otherwise the class must enter a mask before attacking. The old
            // direct-first branch made Retention/Martelo fire before any mask
            // and removed the class mechanic from the runtime trace.
            if (activeMask == 0
                && actions.HasDirectLethalDamage(allowOffDominantElement: false)
                && actions.TryCastFirstLegalDamage(
                    "zobal lethal damage before mask",
                    allowOffDominantFallback: false,
                    lethalOnly: true))
                return true;

            if (activeMask == 0)
            {
                var preferredMask = GetMaskOrder(ctx.DominantElement)
                    .Select(mask => new
                    {
                        Mask = mask,
                        Spells = GetDamageSpellsForMask(ctx, spells, mask)
                            .Where(spellId => actions.IsSpellKnown(spellId)
                                && AdventurerActions.IsDirectOffensiveSpell(
                                    ctx.Fighter.GetSpell(spellId)))
                            .ToArray()
                    })
                    .FirstOrDefault(entry => actions.IsSpellKnown(entry.Mask)
                        && entry.Spells.Length > 0);

                if (preferredMask != null
                    && EnsureMask(ctx, actions, preferredMask.Mask))
                {
                    changedMaskThisTurn = true;
                    // Intent collection stops after the mask proposal. The
                    // execution pass will refresh state and replan the hit.
                    if (actions.IsCollectingIntents)
                        return true;

                    ctx.Refresh();
                    activeMask = GetMaskOrder(ctx.DominantElement)
                        .FirstOrDefault(mask => actions.HasState(ctx.Fighter, MaskState(mask)));
                    if (TryCastDamage(
                        actions,
                        preferredMask.Spells,
                        allowMove,
                        "attack after preferred mask"))
                        return true;
                }
            }

            if (activeMask != 0
                && TryCastDamage(
                    actions,
                    GetDamageSpellsForMask(ctx, spells, activeMask),
                    allowMove,
                    "attack with current mask"))
                return true;

            if (activeMask != 0)
            {
                foreach (var spellId in GetDamageSpellsForMask(ctx, spells, activeMask)
                    .Where(actions.IsSpellKnown)
                    .Take(8))
                {
                    var plan = actions.FindCastPlan(spellId, target);
                    ctx.Trace.Info(
                        "Zobal",
                        string.Format(
                            "mask attack unavailable spell={0} mask={1} plan={2} move={3} history={4}",
                            spellId,
                            activeMask,
                            plan != null ? "yes" : "no",
                            plan != null ? plan.MovementCost : -1,
                            actions.CanCastByHistory(spellId, target?.Cell)));
                }
            }

            var alternateMasks = GetMaskOrder(ctx.DominantElement)
                .Where(actions.IsSpellKnown)
                .Where(mask => activeMask == 0
                    || MaskState(mask) != MaskState(activeMask))
                .Select(mask => new
                {
                    Mask = mask,
                    Spells = GetDamageSpellsForMask(ctx, spells, mask).ToArray()
                })
                .Where(entry => entry.Spells.Length > 0)
                .ToArray();

            if (!ZobalTacticalRules.ShouldTryAlternateMask(
                    activeMask != 0,
                    alternateMasks.Length > 0,
                    changedMaskThisTurn))
            {
                ctx.Trace.Info("Zobal", "current mask has no legal attack; keeping mask");
                return false;
            }

            foreach (var alternate in alternateMasks)
            {
                if (!EnsureMask(ctx, actions, alternate.Mask))
                    continue;

                changedMaskThisTurn = true;
                // During intent collection the mask is not applied to the
                // live fighter yet. Stop after proposing the first preferred
                // mask; continuing would propose every mask and the planner
                // could not know which state the follow-up attack expects.
                if (actions.IsCollectingIntents)
                    return true;

                ctx.Refresh();
                var attacked = TryCastDamage(
                    actions,
                    alternate.Spells,
                    allowMove,
                    "attack after alternate mask");
                ctx.Trace.Info(
                    "Zobal",
                    string.Format(
                    "mask={0} attack={1} target={2}",
                    alternate.Mask,
                    attacked,
                    target?.Id ?? 0));
                return attacked;
            }

            ctx.Trace.Info("Zobal", "attack unavailable target=" + (target?.Id ?? 0));
            return false;
        }

        private static bool TryProgressTowardAttack(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null
                || actions == null
                || target == null
                || !ctx.Fighter.CanMove()
                || ctx.Fighter.MP <= 0)
            {
                return false;
            }

            var movementPolicy = AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Zobal)?.MovementPolicy;
            if (movementPolicy == null)
                return false;

            if (ctx.Fighter.AP > 2
                && DistanceBetween(ctx.Fighter, target) > 4
                && actions.IsSpellKnown(Reuche)
                && actions.TryCast(Reuche, target, "rush to reach attack range"))
            {
                ctx.Trace.Info("Zobal", "rush spell=Reuche target=" + target.Id);
                return true;
            }

            Cell moveCell;
            string reason;
            if ((!movementPolicy.TryFindAttackPreparationCell(ctx, actions, out moveCell, out reason)
                    && !movementPolicy.TryFindProgressCell(ctx, actions, out moveCell, out reason))
                || moveCell == null
                || moveCell.Id == ctx.Fighter.Cell?.Id)
            {
                ctx.Trace.Info("Zobal", "progress unavailable target=" + target.Id);
                return false;
            }

            var moved = actions.TryMoveToCell(moveCell, "Zobal progress toward attack");
            if (moved)
            {
                ctx.Trace.Info(
                    "Zobal",
                    string.Format("progress cell={0} target={1} reason={2}", moveCell.Id, target.Id, reason ?? "policy"));
            }

            return moved;
        }

        private static bool TryProgressFallback(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            ref bool attempted)
        {
            attempted = true;
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            var movementPolicy = AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Zobal)?.MovementPolicy;
            if (movementPolicy == null
                || !ctx.Fighter.CanMove()
                || ctx.Fighter.MP <= 0)
            {
                return false;
            }

            Cell moveCell;
            string reason;
            if (!movementPolicy.TryFindProgressCell(ctx, actions, out moveCell, out reason)
                || moveCell == null
                || moveCell.Id == ctx.Fighter.Cell?.Id)
            {
                ctx.Trace.Info("Zobal", "blocked-los progress fallback unavailable target=" + target.Id);
                return false;
            }

            var moved = actions.TryMoveToCell(
                moveCell,
                "Zobal blocked-los progress fallback");
            ctx.Trace.Info(
                "Zobal",
                string.Format(
                    "blocked-los progress fallback cell={0} target={1} moved={2} reason={3}",
                    moveCell.Id,
                    target.Id,
                    moved,
                    reason ?? "policy"));
            return moved;
        }

        private static bool TryCastDamage(
            AdventurerActions actions,
            IEnumerable<int> spells,
            bool allowMove,
            string reason)
        {
            if (actions.TryCastFirstKnownDamage(
                    spells,
                    reason,
                    includeSelfCenteredDamage: true))
                return true;

            if (!allowMove)
                return false;

            // A direct hit that becomes legal after the reposition is a real
            // attack opportunity.  Let the common executor keep that move
            // instead of dropping it only because the generic safety score is
            // conservative for this blocked-line-of-sight case.
            return actions.TryCastFirstKnownDamageAfterMove(
                spells,
                reason + " after reposition",
                allowUnsafeActionMove: true,
                includeSelfCenteredDamage: true);
        }

        private static bool EnsureMask(AdventurerContext ctx, AdventurerActions actions, int mask)
        {
            if (!actions.IsSpellKnown(mask))
                return false;

            if (actions.HasState(ctx.Fighter, MaskState(mask)))
                return true;

            if (!actions.CanCastByHistory(mask, ctx.Fighter.Cell))
            {
                ctx.Trace.Info("Zobal", "mask unavailable by history spell=" + mask);
                return false;
            }

            var preferredMasks = GetMaskOrder(ctx.DominantElement).ToArray();
            var preferenceIndex = Array.IndexOf(preferredMasks, mask);
            var followUpScore = Math.Max(60d, 90d - Math.Max(0, preferenceIndex) * 15d);
            return actions.TryCastSelfBuff(mask, "mask required by attack", followUpScore);
        }

        private static bool IsOwnedMechanicSpell(int spellId)
        {
            return spellId == MasqueDeLIntrepide
                || spellId == MasqueDeLInfatigable
                || spellId == MasqueDuPleutre
                || spellId == MasqueDuCouard
                || spellId == MasqueDuPsychopathe
                || spellId == MasqueDeLHysterique
                || spellId == Plastron
                || spellId == Tortoruga
                || spellId == Reuche
                || spellId == Debandade
                || spellId == Diffraction
                || spellId == Scudo
                || spellId == 13399;
        }

        internal static int MaskState(int mask)
        {
            switch (mask)
            {
                case MasqueDeLIntrepide:
                case MasqueDeLInfatigable:
                    return 98;
                case MasqueDuPsychopathe:
                case MasqueDeLHysterique:
                    return 99;
                default:
                    return 100;
            }
        }

        private static IEnumerable<int> GetMaskOrder(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Earth:
                    return new[] { MasqueDuPsychopathe, MasqueDeLHysterique, MasqueDeLIntrepide, MasqueDeLInfatigable, MasqueDuPleutre, MasqueDuCouard };
                case AdventurerElement.Water:
                    return new[] { MasqueDuPleutre, MasqueDuCouard, MasqueDuPsychopathe, MasqueDeLHysterique, MasqueDeLIntrepide, MasqueDeLInfatigable };
                case AdventurerElement.Air:
                    return new[] { MasqueDeLIntrepide, MasqueDeLInfatigable, MasqueDuPleutre, MasqueDuCouard, MasqueDuPsychopathe, MasqueDeLHysterique };
                default:
                    return new[] { MasqueDuPleutre, MasqueDuCouard, MasqueDuPsychopathe, MasqueDeLHysterique, MasqueDeLIntrepide, MasqueDeLInfatigable };
            }
        }

        private static IEnumerable<int> GetDamageSpells(AdventurerContext ctx)
        {
            if (ctx == null)
                return Enumerable.Empty<int>();

            int[] preferred;
            switch (ctx.DominantElement)
            {
                case AdventurerElement.Earth:
                    preferred = EarthDamage;
                    break;
                case AdventurerElement.Fire:
                    preferred = FireDamage;
                    break;
                case AdventurerElement.Water:
                    preferred = WaterDamage;
                    break;
                case AdventurerElement.Air:
                    preferred = AirDamage;
                    break;
                default:
                    preferred = EarthDamage;
                    break;
            }

            return preferred;
        }

        private static IEnumerable<int> GetDamageSpellsForMask(
            AdventurerContext ctx,
            IEnumerable<int> spellIds,
            int mask)
        {
            if (ctx?.Fighter == null || spellIds == null)
                return Enumerable.Empty<int>();

            var state = MaskState(mask);
            return spellIds.Where(spellId =>
            {
                var level = ctx.Fighter.GetSpell(spellId)?.CurrentSpellLevel;
                if (level == null)
                    return false;

                return IsSpellCompatibleWithMaskState(
                    state,
                    level.StatesRequired,
                    level.StatesForbidden,
                    level.StatesCriterion,
                    ctx.Fighter.HasState);
            });
        }

        internal static bool IsSpellCompatibleWithMaskState(
            int maskState,
            IEnumerable<int> statesRequired,
            IEnumerable<int> statesForbidden,
            string statesCriterion,
            Func<int, bool> hasState)
        {
            var required = (statesRequired ?? Enumerable.Empty<int>()).ToArray();
            var forbidden = (statesForbidden ?? Enumerable.Empty<int>()).ToArray();
            if (forbidden.Contains(maskState)
                || required.Length > 0 && !required.Contains(maskState))
            {
                return false;
            }

            bool criterionSatisfied;
            if (!SpellStateCriterion.TryEvaluate(
                    statesCriterion,
                    stateId => IsMaskStateId(stateId)
                        ? stateId == maskState
                        : hasState != null && hasState(stateId),
                    out criterionSatisfied))
            {
                return false;
            }

            return criterionSatisfied;
        }

        private static bool IsMaskStateId(int stateId)
        {
            return stateId == 98 || stateId == 99 || stateId == 100;
        }

        private static bool TryFlee(AdventurerContext ctx, AdventurerActions actions)
        {
            if (!actions.IsSpellKnown(Debandade) || ctx.Fighter?.Fight?.Map == null)
                return false;

            // Débandade requires the Pleutre mask.  During intent collection
            // the mask is not changed yet, so proposing it from another mask
            // only creates a rejected plan and hides a legal attack.  The
            // execution pass can retry the escape after a real mask switch.
            if (actions.IsCollectingIntents
                && !actions.HasState(ctx.Fighter, MaskState(MasqueDuPleutre)))
            {
                return false;
            }

            var cell = ctx.Fighter.Position.Point.GetAdjacentCells()
                .Select(point => point.CellId >= 0 && point.CellId < ctx.Fighter.Fight.Map.Cells.Length
                    ? ctx.Fighter.Fight.Map.Cells[point.CellId]
                    : null)
                .Where(candidate => candidate != null && ctx.Fighter.Fight.IsCellFree(candidate))
                .OrderByDescending(candidate => DistanceToNearestEnemy(ctx, candidate))
                .ThenBy(candidate => candidate.Id)
                .FirstOrDefault();

            return cell != null && actions.TryCastOnCell(Debandade, cell, "emergency flee");
        }

        private static bool IsSurrounded(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null)
                return false;

            return IsTackled(ctx)
                || ctx.Enemies.Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && DistanceBetween(ctx.Fighter, enemy) <= 1) >= 2;
        }

        private static bool IsTackled(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Cell != null && ctx.Fighter.GetTacklers(ctx.Fighter.Cell).Any();
        }

        private static Func<FightActor, bool> IsRealAlly(FightActor self)
        {
            return ally => ally != null
                && ally != self
                && ally.IsAlive()
                && !(ally is SummonedMonster);
        }

        private static int DistanceBetween(FightActor left, FightActor right)
        {
            return left?.Cell == null || right?.Cell == null
                ? int.MaxValue
                : (int)left.Position.Point.ManhattanDistanceTo(right.Position.Point);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : actor.LifePoints / (double)actor.MaxLifePoints;
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)new MapPoint(cell).ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
        }
    }
}

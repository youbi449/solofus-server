using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class PandawaAdventurerController
    {
        private const int Bombance = 12804;
        private const int BombanceState = 498;
        private const int Pandanlku = 12798;
        private const int Karcham = 12787;

        public void PlayTurn(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return;

            ctx.Trace.Info("Pandawa", "controller=state placement dominant-damage movement-policy");
            var movementPolicy = AdventurerBreedPolicyRegistry.Instance
                .Resolve(PlayableBreedEnum.Pandawa)?.MovementPolicy;
            var target = SelectTarget(ctx, actions);
            if (target == null)
            {
                actions.EndTurnSafe();
                return;
            }

            // During intent collection PA and states do not change.  Running
            // the full tactical loop here therefore repeats the same costly
            // projection search several times and floods the proposal list.
            // Keep the module's class mechanic as one cheap intention; the
            // common planner will compare it with every direct damage option.
            if (actions.IsCollectingIntents)
            {
                TryCollectMechanicIntent(ctx, actions, target);
                return;
            }

            for (var attempt = 0; attempt < 10 && ctx.Fighter != null && ctx.Fighter.AP > 0; attempt++)
            {
                target = SelectTarget(ctx, actions) ?? target;

                if (TryCarryAndThrow(ctx, actions, target))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (TryBombance(ctx, actions, target))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (AdventurerSemanticActionExecutor.TryExecute(
                    ctx,
                    actions,
                    AdventurerCombatRole.MeleeBruiser,
                    "pandawa semantic main action",
                    IsUsefulPandawaAction)
                    || TryDamage(ctx, actions, target))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (TryPandanlku(ctx, actions, target, movementPolicy))
                {
                    ctx.Refresh();
                    if (actions.IsCollectingIntents)
                        break;
                    continue;
                }

                if (TryMoveWithPolicy(ctx, actions, target, movementPolicy))
                {
                    // One movement plan is enough for this turn. Re-entering
                    // the loop scans the same board again and the direct
                    // fallback below can already spend any remaining AP.
                    ctx.Refresh();
                    break;
                }

                ctx.Trace.Info("Pandawa", "no attack available; movement policy found no useful cell");
                break;
            }

            target = SelectTarget(ctx, actions) ?? target;
            if (!actions.IsCollectingIntents
                && ctx.Fighter != null
                && ctx.Fighter.AP > 0
                && (AdventurerSemanticActionExecutor.TryExecute(
                        ctx,
                        actions,
                        AdventurerCombatRole.MeleeBruiser,
                        "pandawa semantic residual action",
                        IsUsefulPandawaAction)
                    || TryDamage(ctx, actions, target)))
            {
                ctx.Refresh();
            }

            if (ctx.Fighter != null && ctx.Fighter.AP > 0 && movementPolicy != null)
                movementPolicy.ApplyEndTurn(ctx, actions, SelectTarget(ctx, actions) ?? target);
        }

        private static bool TryCollectMechanicIntent(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            // The proposal must carry the same projected improvement as the
            // execution path. A fixed score made Bombance compete with real
            // damage without proving that the state opened a legal follow-up.
            return TryBombance(ctx, actions, target);
        }

        private static bool TryCarryAndThrow(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (!actions.IsSpellKnown(Karcham)
                || target?.Cell == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.AP < 1)
            {
                return false;
            }

            var contributed = false;
            if (!ctx.Fighter.IsCarrying())
            {
                var distance = ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
                if (distance != 1
                    || !actions.TryCast(Karcham, target, "pandawa carry adjacent enemy before repositioning"))
                {
                    return false;
                }

                contributed = true;
                ctx.Refresh();
            }

            if (!ctx.Fighter.IsCarrying() || ctx.Fighter.AP < 1)
                return contributed;

            var origin = ctx.Fighter.Position.Point;
            var throwCells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell))
                .Select(cell => new
                {
                    Cell = cell,
                    Distance = origin.ManhattanDistanceTo(new MapPoint(cell))
                })
                .Where(entry => entry.Distance == 1)
                .OrderBy(entry => entry.Distance)
                .ThenByDescending(entry => DistanceToNearestAlly(ctx, entry.Cell))
                .ThenBy(entry => entry.Cell.Id)
                .Select(entry => entry.Cell)
                .Take(30);

            foreach (var cell in throwCells)
            {
                if (!actions.TryCastOnCell(
                    Karcham,
                    cell,
                    "pandawa throw carried enemy to dominant attack range"))
                {
                    continue;
                }

                ctx.Trace.Info("Pandawa", $"carry_throw target={target.Id} destination={cell.Id}");
                return true;
            }

            return contributed;
        }

        private static bool TryBombance(AdventurerContext ctx, AdventurerActions actions, FightActor target)
        {
            if (!actions.IsSpellKnown(Bombance)
                || ctx.Fighter.HasState(BombanceState))
                return false;

            var directDamage = GetProjectedDamage(ctx, actions, target, ctx.Fighter.AP, false);
            var bombanceDamage = GetProjectedDamage(
                ctx,
                actions,
                target,
                ctx.Fighter.AP - GetSpellApCost(ctx, Bombance),
                true);
            if (bombanceDamage <= directDamage)
            {
                ctx.Trace.Info("Pandawa", $"Bombance skipped direct={directDamage} setup={bombanceDamage}");
                return false;
            }

            return actions.TryCastSelfBuff(
                Bombance,
                "bombance opens a stronger dominant damage plan",
                Math.Max(1d, bombanceDamage - directDamage));
        }

        private static bool TryDamage(AdventurerContext ctx, AdventurerActions actions, FightActor target)
        {
            // The first tactical target may be out of range while another
            // enemy is already attackable. A real Pandawa checks the other
            // visible targets before spending MP on a reposition.
            var targets = AdventurerActions.GetPreferredEnemyTargets(ctx)
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => target == null || enemy.Id != target.Id ? 1 : 0)
                .ThenBy(enemy => enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ToList();

            foreach (var candidateTarget in targets)
            {
                foreach (var spellId in BreedElementPriorityRegistry.GetDominantElementSpells(ctx))
                {
                    if (!PandawaMechanicAdvisor.IsStateGatedAirDamageReady(ctx, spellId))
                        continue;

                    var spell = ctx.Fighter.GetSpell(spellId);
                    var plan = spell == null ? null : actions.FindCastPlan(spellId, candidateTarget);
                    if (spell == null
                        || plan == null
                        || !AdventurerActions.IsDirectOffensiveSpell(spell)
                        || (plan.MovementCost == 0
                            ? !actions.TryCastDamage(spellId, candidateTarget, "dominant element damage")
                            : !actions.TryCastFirstKnownDamageAfterMove(
                                new[] { spellId },
                                "dominant element damage after reposition")))
                    {
                        continue;
                    }

                    return true;
                }
            }

            return false;
        }

        private static bool TryPandanlku(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            AdventurerMovementPolicy movementPolicy)
        {
            if (movementPolicy == null
                || !actions.IsSpellKnown(Pandanlku)
                || ctx.Fighter.AP < GetSpellApCost(ctx, Pandanlku)
                || target?.Cell == null
                || ctx.Fighter.Cell == null)
                return false;

            Cell currentCell;
            string currentReason;
            if (movementPolicy.TryFindProgressCell(ctx, out currentCell, out currentReason))
                return false;

            var extraMovementOpensDamage = BreedElementPriorityRegistry
                .GetDominantElementSpells(ctx)
                .Any(spellId =>
                {
                        var spell = ctx.Fighter.GetSpell(spellId);
                        return spell != null
                        && PandawaMechanicAdvisor.IsStateGatedAirDamageReady(ctx, spellId)
                        && spell.Semantic != null
                        && AdventurerActions.IsDirectOffensiveSpell(spellId, spell.Semantic)
                        && actions.FindCastPlanWithAdditionalMovement(spellId, target, 3) != null;
                });
            var distance = new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(new MapPoint(target.Cell));
            if (distance <= movementPolicy.GetEffectiveMaxDistance(ctx) || !extraMovementOpensDamage)
                return false;

            return actions.TryCastSelfBuff(Pandanlku, "pandanlku only when extra movement opens damage");
        }

        private static bool TryMoveWithPolicy(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            AdventurerMovementPolicy movementPolicy)
        {
            if (movementPolicy == null || !ctx.Fighter.CanMove())
                return false;

            Cell moveCell = null;
            string reason = null;
            var targetProgress = BreedElementPriorityRegistry
                .GetDominantElementSpells(ctx)
                .Select(spellId => actions.GetKnownSpellFacts().FirstOrDefault(fact => fact?.SpellId == spellId))
                .Where(fact => fact != null)
                .Any(fact => movementPolicy.TryFindTargetProgressCell(
                    ctx,
                    actions,
                    target,
                    fact,
                    out moveCell,
                    out reason));
            if ((!targetProgress
                    && !movementPolicy.TryFindAttackPreparationCell(ctx, actions, out moveCell, out reason)
                    && !movementPolicy.TryFindProgressCell(ctx, out moveCell, out reason))
                || moveCell == null
                || moveCell.Id == ctx.Fighter.Cell?.Id)
                return false;

            return actions.TryMoveToCell(
                moveCell,
                "Pandawa movement policy " + (reason ?? "attack preparation"),
                allowTackleRiskWithRemainingAp: targetProgress);
        }

        private static FightActor SelectTarget(AdventurerContext ctx, AdventurerActions actions)
        {
            return (ctx.Enemies ?? new List<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => new
                {
                    Enemy = enemy,
                    Damage = GetProjectedDamage(ctx, actions, enemy, ctx.Fighter.AP, false)
                })
                .OrderByDescending(entry => entry.Damage >= entry.Enemy.LifePoints ? 1 : 0)
                .ThenByDescending(entry => entry.Damage)
                // If no current-cell attack exists, choose the nearest
                // throwable enemy instead of the highest-HP target.  The
                // latter left Pandawa idle while an adjacent blocker could
                // have been carried/thrown to create the next attack.
                .ThenBy(entry => entry.Damage <= 0
                    ? entry.Enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point)
                    : long.MaxValue)
                .ThenByDescending(entry => entry.Enemy.MaxLifePoints)
                .ThenBy(entry => entry.Enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .Select(entry => entry.Enemy)
                .FirstOrDefault();
        }

        private static int GetProjectedDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int availableAp,
            bool afterBombance)
        {
            if (target == null || availableAp <= 0)
                return 0;

            var options = new List<DamageOption>();
            foreach (var spellId in BreedElementPriorityRegistry.GetDominantElementSpells(ctx))
            {
                if (!PandawaMechanicAdvisor.IsStateGatedAirDamageReady(ctx, spellId))
                    continue;

                var spell = ctx.Fighter.GetSpell(spellId);
                var semantic = spell?.Semantic;
                if (spell == null
                    || semantic == null
                    || semantic.ApCost <= 0
                    || !AdventurerActions.IsDirectOffensiveSpell(spellId, semantic))
                    continue;

                var plan = actions.FindCastPlan(spellId, target);
                if (plan == null && afterBombance)
                    plan = actions.FindCastPlanAfterState(spellId, target, BombanceState);
                if (plan == null)
                    continue;

                var maxCasts = semantic.MaxCastPerTurn > 0
                    ? semantic.MaxCastPerTurn
                    : Math.Max(1, availableAp / semantic.ApCost);
                if (semantic.MaxCastPerTarget > 0)
                    maxCasts = Math.Min(maxCasts, semantic.MaxCastPerTarget);
                options.Add(new DamageOption(semantic.ApCost, semantic.TotalAverageDamage, maxCasts));
            }

            var best = new int[availableAp + 1];
            foreach (var option in options)
            {
                for (var ap = option.ApCost; ap <= availableAp; ap++)
                {
                    var casts = Math.Min(option.MaxCasts, ap / option.ApCost);
                    for (var count = 1; count <= casts; count++)
                        best[ap] = Math.Max(best[ap], best[ap - count * option.ApCost] + count * option.Damage);
                }
            }

            return Math.Min(target.LifePoints, best[availableAp]);
        }

        private static int GetSpellApCost(AdventurerContext ctx, int spellId)
        {
            var spell = ctx?.Fighter?.GetSpell(spellId);
            return spell?.CurrentSpellLevel == null ? int.MaxValue : (int)spell.CurrentSpellLevel.ApCost;
        }

        private static bool IsUsefulPandawaAction(AdventurerCandidate candidate)
        {
            return candidate != null
                && !IsOwnedMechanicSpell(candidate.SpellId)
                && !candidate.IsSummon
                && (candidate.IsDamage || candidate.IsControl || candidate.IsDebuff);
        }

        private static int DistanceToNearestAlly(AdventurerContext ctx, Cell cell)
        {
            if (cell == null || ctx?.Allies == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Allies
                .Where(ally => ally != null
                    && ally.IsAlive()
                    && ally.Id != ctx.Fighter.Id
                    && ally.Cell != null)
                .Select(ally => (int)point.ManhattanDistanceTo(ally.Position.Point))
                .ToArray();
            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }

        private static bool IsOwnedMechanicSpell(int spellId)
        {
            return spellId == PandawaMechanicAdvisor.Stabilisation
                || spellId == Bombance
                || spellId == Pandanlku;
        }

        private sealed class DamageOption
        {
            public DamageOption(int apCost, int damage, int maxCasts)
            {
                ApCost = apCost;
                Damage = Math.Max(0, damage);
                MaxCasts = Math.Max(1, maxCasts);
            }

            public int ApCost { get; private set; }
            public int Damage { get; private set; }
            public int MaxCasts { get; private set; }
        }
    }
}

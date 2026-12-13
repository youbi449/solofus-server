using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SramTrapAdvisor : IBreedMechanicAdvisor, IBreedMechanicPathAdvisor
    {
        private const int Peur = 12908;
        private const int Invisibility = 12913;

        public PlayableBreedEnum Breed => PlayableBreedEnum.Sram;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            var target = actions.SelectBestEnemy();
            var phase = Policies.SramPhaseController.GetPhase(ctx);

            // During the direct phase, a visible Sram attacks instead of
            // preparing a new trap cycle.
            if (phase == Policies.SramCombatPhase.Direct
                && ctx.Fighter.VisibleState != GameActionFightInvisibilityStateEnum.INVISIBLE
                && actions.HasCurrentCellDirectDamage()
                && actions.TryCastFirstLegalDamage(
                    "advisor: sram reason=direct_damage_before_trap"))
            {
                ctx.Refresh();
                return true;
            }

            if (phase != Policies.SramCombatPhase.Preparation)
                return false;

            if (!HasOwnedTrap(ctx)
                && target?.Cell != null
                && ctx.Fighter.VisibleState != GameActionFightInvisibilityStateEnum.INVISIBLE
                && actions.IsSpellKnown(Invisibility)
                && ShouldProposeInvisibility(
                    IsEnemyAdjacent(ctx),
                    CanFollowInvisibilityWithTrap(ctx, actions, target))
                && AdventurerMechanicExecution.TryExecuteSelf(
                    actions,
                    ctx,
                    Invisibility,
                    IsEnemyAdjacent(ctx)
                        ? "advisor: sram reason=invisibility_escape_tackle"
                        : "advisor: sram reason=invisibility_before_trap_setup",
                    followUpScore: IsEnemyAdjacent(ctx) ? 220d : 180d))
            {
                ctx.Refresh();
                return true;
            }

            if (!HasOwnedTrap(ctx) && TryPlaceElementTrap(ctx, actions, target))
            {
                ctx.Refresh();
                return true;
            }

            if (!HasOwnedTrap(ctx))
                return false;

            if (actions.IsSpellKnown(Peur)
                && TryTriggerOwnedTrapWithPeur(ctx, actions, target))
            {
                ctx.Trace.Info("Sram", "trap_payoff=peur target_into_existing_trap");
                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryPlaceElementTrap(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (target?.Cell == null || ctx.Fighter?.Fight?.Map == null)
                return false;

            var trapSpells = actions.GetKnownSpellFacts()
                .Where(fact => fact?.Semantic != null
                    && fact.Semantic.HasCapability(SpellCapability.PlacesTrap)
                    && Policies.SramAdventurerPolicy.IsTrapAllowed(ctx, fact.SpellId))
                .Where(fact =>
                {
                    var spell = fact.Spell;
                    return spell?.CurrentSpellLevel != null
                        && CanSearchTrapGeometry(
                            ctx.Fighter.AP,
                            (int)spell.CurrentSpellLevel.ApCost);
                })
                .Select(fact => fact.SpellId)
                .ToArray();
            if (trapSpells.Length == 0)
                return false;

            var origin = ctx.Fighter.Position.Point;
            var targetPoint = target.Position.Point;
            var cells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) >= 3)
                .OrderByDescending(cell => HasPeurSourceCell(ctx.Fighter.Fight, target, cell))
                .ThenByDescending(cell => IsPushPayoffCell(origin, targetPoint, new MapPoint(cell)))
                .ThenBy(cell => targetPoint.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(24)
                .ToArray();

            foreach (var spellId in trapSpells)
            foreach (var cell in cells)
            {
                if (!AdventurerMechanicExecution.TryExecuteOnCell(
                    actions,
                    spellId,
                    cell,
                    "advisor: sram reason=element_trap_after_invisibility"))
                    continue;

                ctx.Trace.Info("Sram", $"trap_setup=spell#{spellId} cell={cell.Id}");
                return true;
            }

            return false;
        }

        internal static bool CanSearchTrapGeometry(int availableAp, int spellApCost)
        {
            return AdventurerActions.HasEnoughApForCastPlanning(availableAp, spellApCost);
        }

        internal static bool ShouldProposeInvisibility(
            bool enemyAdjacent,
            bool canFollowWithTrap)
        {
            // Invisibility without a trap follow-up is only justified to break
            // tackle and flee. Otherwise the Sram stays visible and fights.
            return enemyAdjacent || canFollowWithTrap;
        }

        private static bool IsEnemyAdjacent(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null || ctx.Enemies == null)
                return false;

            var origin = ctx.Fighter.Position.Point;
            return ctx.Enemies.Any(enemy =>
                enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && origin.ManhattanDistanceTo(enemy.Position.Point) <= 1);
        }

        private static bool CanFollowInvisibilityWithTrap(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (target?.Cell == null
                || ctx?.Fighter == null)
            {
                return false;
            }

            var invisibility = ctx.Fighter.GetSpell(Invisibility);
            var invisibilityCost = invisibility?.CurrentSpellLevel != null
                ? (int)invisibility.CurrentSpellLevel.ApCost
                : 2;
            var remainingAp = ctx.Fighter.AP - invisibilityCost;
            if (remainingAp <= 0)
                return false;

            return actions.GetKnownSpellFacts()
                .Where(fact => fact?.Semantic != null
                    && fact.Semantic.HasCapability(SpellCapability.PlacesTrap)
                    && Policies.SramAdventurerPolicy.IsTrapAllowed(ctx, fact.SpellId)
                    && fact.Spell?.CurrentSpellLevel != null
                    && CanSearchTrapGeometry(
                        remainingAp,
                        (int)fact.Spell.CurrentSpellLevel.ApCost))
                .Any(fact => Policies.SramAdventurerPolicy.HasReachableTrapSetup(
                    ctx,
                    actions,
                    fact.SpellId,
                    fact.Semantic));
        }

        private static bool IsPushPayoffCell(MapPoint source, MapPoint target, MapPoint trap)
        {
            return source.IsOnSameLine(target)
                && target.IsOnSameLine(trap)
                && source.ManhattanDistanceTo(trap) > source.ManhattanDistanceTo(target)
                && target.ManhattanDistanceTo(trap) <= 2;
        }

        private static bool HasPeurSourceCell(IFight fight, FightActor target, Cell trapCell)
        {
            if (fight?.Map?.Cells == null || target?.Cell == null || trapCell == null)
                return false;

            var trapPoint = new MapPoint(trapCell);
            return fight.Map.Cells.Any(cell =>
            {
                if (cell == null
                    || !cell.Walkable
                    || cell.NonWalkableDuringFight
                    || !fight.IsCellFree(cell))
                {
                    return false;
                }

                var point = new MapPoint(cell);
                var adjacent = point.GetCellInDirection(point.OrientationTo(trapPoint), 1);
                return adjacent != null && adjacent.CellId == target.Cell.Id;
            });
        }

        public IEnumerable<short> GetForbiddenPathCells(IFight fight, CompanionActor fighter)
        {
            if (fight?.Map?.Cells == null || fighter == null)
                return Enumerable.Empty<short>();

            var traps = fight.GetTriggers()
                .OfType<Trap>()
                .Where(trap => trap?.Caster != null
                    && trap.Caster.Id == fighter.Id
                    && trap.CenterCell != null)
                .ToArray();
            return fight.Map.Cells
                .Where(cell => cell != null && traps.Any(trap => IsOwnedTrapHazard(
                    fighter.Id,
                    trap.Caster.Id,
                    (int)new MapPoint(cell).ManhattanDistanceTo(new MapPoint(trap.CenterCell)),
                    Policies.SramAdventurerPolicy.GetTrapSafetyRadius(trap.Shape.Size))))
                .Select(cell => cell.Id)
                .ToArray();
        }

        internal static bool IsOwnedTrapHazard(
            double fighterId,
            double trapCasterId,
            int distance,
            int safetyRadius)
        {
            return fighterId == trapCasterId && distance <= safetyRadius;
        }

        private static bool TryTriggerOwnedTrapWithPeur(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (target?.Cell == null || ctx?.Fighter?.Fight == null)
                return false;

            var targetPoint = target.Position.Point;
            var traps = ctx.Fighter.Fight.GetTriggers().OfType<Trap>()
                .Where(trap => trap.Caster == ctx.Fighter && trap.CenterCell != null)
                .OrderBy(trap => targetPoint.ManhattanDistanceTo(new MapPoint(trap.CenterCell)))
                .ToArray();

            foreach (var trap in traps)
            {
                var trapPoint = new MapPoint(trap.CenterCell);
                var sourceCells = ctx.Fighter.Fight.Map.Cells
                    .Where(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && (cell.Id == ctx.Fighter.Cell.Id || ctx.Fighter.Fight.IsCellFree(cell)))
                    .Where(cell =>
                    {
                        var point = new MapPoint(cell);
                        var orientation = point.OrientationTo(trapPoint);
                        var adjacent = point.GetCellInDirection(orientation, 1);
                        return adjacent != null && adjacent.CellId == target.Cell.Id;
                    })
                    .OrderBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                    .ThenBy(cell => cell.Id)
                    .ToArray();

                ctx.Trace.Info(
                    "Sram",
                    $"trap_payoff_scan sram={ctx.Fighter.Cell.Id} target={target.Cell.Id} trap={trap.CenterCell.Id} sources={string.Join(",", sourceCells.Select(cell => cell.Id))}");

                foreach (var sourceCell in sourceCells)
                {
                    if (ctx.Fighter.Cell.Id != sourceCell.Id
                        && !actions.TryMoveToCell(
                            sourceCell,
                            "sram move opposite target for peur trap payoff",
                            allowTackleRiskWithRemainingAp: true,
                            allowTacticalDamageMove: true,
                            allowBoundAction: true))
                        continue;

                    ctx.Refresh();
                    if (ctx.Fighter.Cell.Id != sourceCell.Id)
                        continue;

                    return AdventurerMechanicExecution.TryExecuteOnCell(
                        actions,
                        Peur,
                        trap.CenterCell,
                        "advisor: sram reason=peur_to_owned_trap");
                }
            }

            return false;
        }

        private static bool HasOwnedTrap(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers().OfType<Trap>().Any(entry => entry.Caster == ctx.Fighter);
        }
    }
}

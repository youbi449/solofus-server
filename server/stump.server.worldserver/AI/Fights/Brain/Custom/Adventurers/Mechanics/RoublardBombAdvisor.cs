using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class RoublardBombAdvisor : IBreedMechanicCandidateAdvisor, IBreedMechanicMovementAdvisor, IBreedMechanicPathAdvisor
    {
        private const int Detonateur = 13432;
        private const int Etoupille = 13470;
        private const int Botte = 13434;
        private const int PiegeMagnetique = 13484;
        private const int MagnetTrapDetonationRadius = 3;
        private const int Aimantation = 13437;
        private const int Entourloupe = 13439;
        private const int Remission = 13445;
        private const int Poudre = 13441;
        private const int DernierSouffle = 13446;
        private const int Kaboom = 13450;
        private const int Recel = 13477;
        // Bombarde (14415) is the base profile of the Mitraille pair; 13483 is
        // the alternate variant, never learned by a companion, so the
        // branches below were unreachable.
        private const int Mitraille = 14415;
        private const int Roublabot = 13429;
        private const int Plombage = 13488;
        internal const int PreservedWallDetonationBar = 1000000;

        public PlayableBreedEnum Breed => PlayableBreedEnum.Roublard;

        // Roublard actions are selected by AdventurerPlanner through EvaluateCandidate.
        // This method deliberately performs no cast and keeps the generic advisor contract intact.
        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            return false;
        }

        public static void CollectWallPreparationIntent(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map?.Cells == null
                || ctx.Fighter.Cell == null
                || ctx.Fighter.MP <= 0
                || actions == null
                || RoublardAdventurerPolicy.HasBombActionCastThisRound(ctx))
            {
                return;
            }

            var target = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => enemy.LifePoints)
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();
            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, target);
            if (target == null)
                return;
            if (!RoublardAdventurerPolicy.ShouldCollectMovementOnlyWallPreparation(
                    EstimateReachableDirectTurnDamage(ctx)))
            {
                return;
            }
            if (snapshot.ActiveBombs < 2 || snapshot.WallCells.Length == 0)
            {
                TryCollectBombPlacementPreparation(ctx, actions, target, snapshot);
                return;
            }

            var botte = ctx.Fighter.GetSpell(Botte);
            var aimantation = ctx.Fighter.GetSpell(Aimantation);
            if (!RoublardAdventurerPolicy.ShouldDeferWallControlToNextTurn(
                ctx.Fighter.AP,
                (int)(botte?.CurrentSpellLevel?.ApCost ?? 0),
                (int)(aimantation?.CurrentSpellLevel?.ApCost ?? 0)))
            {
                return;
            }

            var controlSpells = new[] { Botte, Aimantation }
                .Where(spellId => ctx.Fighter.GetSpell(spellId) != null)
                .Select(spellId => new
                {
                    SpellId = spellId,
                    Centers = RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, spellId)
                        .Where(center => center != null)
                        .ToArray()
                })
                .Where(entry => entry.Centers.Length > 0)
                .ToArray();
            if (controlSpells.Length == 0)
            {
                TryCollectBombPlacementPreparation(ctx, actions, target, snapshot);
                return;
            }

            var hasImmediateControl = controlSpells.Any(entry => entry.Centers.Any(center =>
                actions.CanCastOnCellFromCell(entry.SpellId, ctx.Fighter.Cell, center)
                && RoublardWallControlGeometry.FindEnemyEntry(
                    ctx,
                    entry.SpellId,
                    center,
                    snapshot,
                    ctx.Fighter.Cell) != null));
            if (hasImmediateControl)
                return;

            var pathfinder = new Pathfinder(
                new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var preparations = new List<WallPreparationCandidate>();
            foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
            {
                if (point == null
                    || point.CellId < 0
                    || point.CellId >= ctx.Fighter.Fight.Map.Cells.Length
                    || point.CellId == ctx.Fighter.Cell.Id)
                {
                    continue;
                }

                var sourceCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                var path = pathfinder.FindPath(
                    ctx.Fighter.Cell.Id,
                    sourceCell.Id,
                    false,
                    ctx.Fighter.MP);
                if (sourceCell == null
                    || path == null
                    || path.IsEmpty()
                    || path.EndCell?.Id != sourceCell.Id
                    || path.MPCost <= 0
                    || path.MPCost > ctx.Fighter.MP)
                {
                    continue;
                }

                var movement = new RoublardBombAdvisor().EvaluateMovementCell(
                    ctx,
                    sourceCell,
                    target,
                    false);
                if (!movement.Accepted)
                    continue;

                foreach (var entry in controlSpells)
                {
                    foreach (var center in entry.Centers)
                    {
                        if (!actions.CanCastOnCellFromCell(entry.SpellId, sourceCell, center))
                            continue;

                            var control = RoublardWallControlGeometry.FindEnemyEntry(
                                ctx,
                                entry.SpellId,
                                center,
                                snapshot,
                                sourceCell);
                            if (control == null)
                                continue;

                            preparations.Add(new WallPreparationCandidate
                            {
                                Option = new RoublardWallPreparationOption(
                                    sourceCell.Id,
                                    path.MPCost,
                                    true,
                                    true,
                                    GetPreparationPayoff(control, snapshot)),
                            Cell = sourceCell,
                            Control = control,
                            SpellId = entry.SpellId
                        });
                    }
                }
            }

            var selectedOption = RoublardTacticalEvaluator.ChooseWallPreparation(
                preparations.Select(entry => entry.Option));
            var selected = selectedOption == null
                ? null
                : preparations
                    .Where(entry => entry.Option.CellId == selectedOption.CellId
                        && entry.Option.Payoff == selectedOption.Payoff)
                    .OrderBy(entry => entry.SpellId)
                    .FirstOrDefault();
            if (selected == null)
            {
                TryCollectBombPlacementPreparation(ctx, actions, target, snapshot);
                return;
            }

            var proposalCount = actions.ProposedCandidates.Count;
            if (!actions.TryMoveToCell(
                    selected.Cell,
                    "prepare verified bomb wall control next turn",
                    allowTackleRiskWithRemainingAp: true,
                    traceFailedMove: false))
            {
                return;
            }

            actions.FlushPendingIntentMovement();
            var candidate = actions.ProposedCandidates
                .Skip(proposalCount)
                .FirstOrDefault(entry => entry != null
                    && entry.IsMovement
                    && entry.MoveCell?.Id == selected.Cell.Id);
            if (candidate == null)
                return;

            candidate.Target = selected.Control.Target;
            candidate.TargetId = selected.Control.Target?.Id ?? 0d;
            candidate.ExpectedTargetCellId = selected.Control.Target?.Cell?.Id;
            candidate.ExpectedPayoff = selected.Option.Payoff;
            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = selected.Option.Payoff;
            candidate.MechanicPayoffReason = "movement opens verified bomb wall control";
            candidate.MechanicPriority = AdventurerCandidatePriority.BombWall;
            candidate.IntentPurpose = $"prepare spell#{selected.SpellId} {selected.Control.Reason} next turn";
            candidate.AbandonCondition = "enemy, bomb wall, or cast geometry changes";
            candidate.Reason = "prepare verified bomb wall control next turn";
        }

        private static bool TryCollectBombPlacementPreparation(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            if (snapshot == null || snapshot.ActiveBombs <= 0 || snapshot.ActiveBombs >= 3)
                return false;

            var spellId = GetDominantBombSpellId(ctx);
            var spell = ctx.Fighter.GetSpell(spellId);
            var monsterId = GetBombMonsterId(spellId);
            if (spell?.CurrentSpellLevel == null || !monsterId.HasValue)
                return false;

            var bindingTemplateId = GetBombBindingTemplateId(
                ctx,
                new AdventurerCandidate { SpellId = spellId, Spell = spell });
            if (FindWallPlacementCell(
                    ctx,
                    actions,
                    snapshot,
                    ctx.Fighter.Cell,
                    spellId,
                    monsterId.Value,
                    bindingTemplateId) != null)
            {
                return false;
            }

            var pathfinder = new Pathfinder(
                new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
            var options = new List<RoublardWallPreparationOption>();
            foreach (var point in pathfinder.FindReachableCells(ctx.Fighter.Position.Point, ctx.Fighter.MP))
            {
                if (point == null
                    || point.CellId < 0
                    || point.CellId >= ctx.Fighter.Fight.Map.Cells.Length
                    || point.CellId == ctx.Fighter.Cell.Id)
                {
                    continue;
                }

                var sourceCell = ctx.Fighter.Fight.Map.Cells[point.CellId];
                var path = pathfinder.FindPath(
                    ctx.Fighter.Cell.Id,
                    sourceCell.Id,
                    false,
                    ctx.Fighter.MP);
                if (sourceCell == null
                    || path == null
                    || path.IsEmpty()
                    || path.EndCell?.Id != sourceCell.Id
                    || path.MPCost <= 0
                    || path.MPCost > ctx.Fighter.MP)
                {
                    continue;
                }

                var movement = new RoublardBombAdvisor().EvaluateMovementCell(
                    ctx,
                    sourceCell,
                    target,
                    false);
                if (!movement.Accepted)
                    continue;

                var placementCell = FindWallPlacementCell(
                    ctx,
                    actions,
                    snapshot,
                    sourceCell,
                    spellId,
                    monsterId.Value,
                    bindingTemplateId);
                if (placementCell == null)
                    continue;

                options.Add(new RoublardWallPreparationOption(
                    sourceCell.Id,
                    path.MPCost,
                    true,
                    true,
                    1050));
            }

            var selected = RoublardTacticalEvaluator.ChooseWallPreparation(options);
            if (selected == null)
                return false;

            var moveCell = ctx.Fighter.Fight.Map.Cells[selected.CellId];
            var proposalCount = actions.ProposedCandidates.Count;
            if (!actions.TryMoveToCell(
                    moveCell,
                    "prepare verified bomb wall placement next turn",
                    allowTackleRiskWithRemainingAp: false,
                    traceFailedMove: false))
            {
                return false;
            }

            actions.FlushPendingIntentMovement();
            var candidate = actions.ProposedCandidates
                .Skip(proposalCount)
                .FirstOrDefault(entry => entry != null
                    && entry.IsMovement
                    && entry.MoveCell?.Id == moveCell.Id);
            if (candidate == null)
                return false;

            candidate.Target = target;
            candidate.TargetId = target.Id;
            candidate.ExpectedTargetCellId = target.Cell?.Id;
            candidate.ExpectedPayoff = selected.Payoff;
            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = selected.Payoff;
            candidate.MechanicPayoffReason = "movement opens verified bomb wall control";
            candidate.MechanicPriority = AdventurerCandidatePriority.BombWall;
            candidate.IntentPurpose = $"prepare spell#{spellId} bomb wall placement next turn";
            candidate.AbandonCondition = "enemy, bomb network, or cast geometry changes";
            candidate.Reason = "prepare verified bomb wall placement next turn";
            return true;
        }

        private static Cell FindWallPlacementCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            Cell sourceCell,
            int spellId,
            int monsterId,
            int? bindingTemplateId)
        {
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && actions.CanCastOnCellFromCell(spellId, sourceCell, cell))
                .Select(cell => new
                {
                    Cell = cell,
                    Evaluation = RoublardTacticalEvaluator.Evaluate(
                        new RoublardTacticalSnapshot
                        {
                            Bombs = snapshot.Bombs
                                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                                .Select(ToTacticalBomb)
                                .ToArray(),
                            Enemies = BuildEnemyActors(ctx),
                            ProtectedActors = BuildProtectedActors(ctx, sourceCell)
                        },
                        new RoublardTacticalProposal
                        {
                            Kind = RoublardTacticalActionKind.BombPlacement,
                            PlacementFamilyId = monsterId,
                            PlacementBindingTemplateId = bindingTemplateId,
                            PlacementCellId = cell.Id,
                            CanDisplaceEnemyThisTurn = CanPayDisplacementAfterCost(
                                ctx,
                                (int)(ctx.Fighter.GetSpell(spellId)?.CurrentSpellLevel?.ApCost ?? 3))
                        })
                })
                .Where(entry => entry.Evaluation.Accepted && entry.Evaluation.CreatesWall)
                .OrderByDescending(entry => ScoreProjectedGlyphDetonation(
                    ctx,
                    snapshot,
                    monsterId,
                    bindingTemplateId,
                    entry.Cell))
                .ThenBy(entry => new MapPoint(entry.Cell)
                    .ManhattanDistanceTo(ctx.Enemies.First(enemy => enemy != null && enemy.IsAlive()).Position.Point))
                .ThenBy(entry => entry.Cell.Id)
                .Select(entry => entry.Cell)
                .FirstOrDefault();
        }

        private static int GetDominantBombSpellId(AdventurerContext ctx)
        {
            switch (ctx != null ? ctx.DominantElement : AdventurerElement.Unknown)
            {
                case AdventurerElement.Air:
                    return SelectKnownBombVariant(ctx, 13435, 13474);
                case AdventurerElement.Water:
                    return SelectKnownBombVariant(ctx, 13436, 13478);
                case AdventurerElement.Earth:
                    return SelectKnownBombVariant(ctx, 13491, 13486);
                default:
                    return SelectKnownBombVariant(ctx, 13444, 13471);
            }
        }

        private static int SelectKnownBombVariant(AdventurerContext ctx, int baseSpellId, int resilientSpellId)
        {
            if (ctx?.Fighter?.GetSpell(baseSpellId) != null)
                return baseSpellId;
            if (ctx?.Fighter?.GetSpell(resilientSpellId) != null)
                return resilientSpellId;
            return baseSpellId;
        }

        private static int ScoreProjectedGlyphDetonation(
            AdventurerContext ctx,
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            int monsterId,
            int? bindingTemplateId,
            Cell cell)
        {
            var projected = (snapshot?.Bombs ?? Enumerable.Empty<SummonedBomb>())
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .Select(ToTacticalBomb)
                .Concat(new[]
                {
                    new RoublardTacticalBombState
                    {
                        Id = double.MinValue,
                        FamilyId = monsterId,
                        BindingTemplateId = bindingTemplateId ?? 0,
                        CellId = cell.Id
                    }
                })
                .ToArray();
            var enemyCells = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => enemy.Cell.Id);
            return RoublardTacticalEvaluator.ScoreGlyphDetonationOpportunity(projected, enemyCells);
        }

        private static int GetPreparationPayoff(
            RoublardWallControlPlan control,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            return RoublardTacticalEvaluator.ScoreWallControlPlan(
                control != null ? control.Reason : null,
                IsDualHitDestination(control, snapshot));
        }

        private static bool IsDualHitDestination(
            RoublardWallControlPlan control,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            var cell = control?.Destination;
            if (cell == null || snapshot?.Bombs == null || snapshot.WallCells == null)
                return false;

            return snapshot.WallCells.Any(wall => wall != null && wall.Id == cell.Id)
                && snapshot.Bombs.Any(bomb => bomb != null
                    && bomb.Cell != null
                    && bomb.Position.Point.ManhattanDistanceTo(new MapPoint(cell))
                        <= SummonedBomb.ExplosionZone);
        }

        public BreedMechanicCandidateEvaluation EvaluateCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return BreedMechanicCandidateEvaluation.Reject("roublard tactical input missing");

            if (candidate.SpellId == Entourloupe && candidate.Target is SummonedBomb)
            {
                var swap = EvaluateEntourloupeSwap(ctx, candidate);
                if (!swap.Accepted)
                    return BreedMechanicCandidateEvaluation.Reject(swap.Reason);

                return BreedMechanicCandidateEvaluation.Accept(
                    swap.Score,
                    swap.Reason,
                    swap.IsLethal,
                    AdventurerCandidatePriority.BombWall);
            }

            if (candidate.SpellId == Detonateur || candidate.SpellId == Etoupille)
                return EvaluateDetonationCandidate(ctx, candidate);

            if (IsBombSpell(candidate.SpellId))
            {
                var bombEvaluation = RoublardTacticalEvaluator.Evaluate(
                    new RoublardTacticalSnapshot
                    {
                        Bombs = ctx.Fighter.Bombs
                            .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                            .Select(ToTacticalBomb)
                            .ToArray(),
                        Enemies = BuildEnemyActors(ctx),
                        ProtectedActors = BuildProtectedActors(
                            ctx,
                            candidate.MoveCell ?? ctx.Fighter.Cell)
                    },
                    new RoublardTacticalProposal
                    {
                        Kind = RoublardTacticalActionKind.BombPlacement,
                        PlacementFamilyId = GetBombMonsterId(candidate.SpellId),
                        PlacementBindingTemplateId = GetBombBindingTemplateId(ctx, candidate),
                        PlacementCellId = candidate.CastCell?.Id,
                        HasCurrentDirectDamage = new AdventurerActions(ctx)
                            .HasCurrentCellDirectDamage(),
                        CanDisplaceEnemyThisTurn = CanPayDisplacementAfterCost(ctx, candidate.ApCost)
                    });
                if (!bombEvaluation.Accepted)
                    return BreedMechanicCandidateEvaluation.Reject(bombEvaluation.Reason);
            }

            if (candidate.SpellId == Roublabot)
            {
                var botSnapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
                var enemyBesideWall = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                    .Any(enemy => botSnapshot.WallCells.Any(wall =>
                        enemy.Position.Point.IsAdjacentTo(new MapPoint(wall))));
                var hasDirectEntry = ctx.Fighter.GetSpell(Botte) != null
                        && RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, Botte).Any()
                    || ctx.Fighter.GetSpell(Aimantation) != null
                        && RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, Aimantation).Any();
                return botSnapshot.ActiveBombs >= 2
                    && botSnapshot.WallCells.Length > 0
                    && (botSnapshot.MovableEnemies.Length > 0 || enemyBesideWall)
                    && !hasDirectEntry
                    ? BreedMechanicCandidateEvaluation.Accept(10000d, "roublabot enables wall control", false, AdventurerCandidatePriority.BombWall)
                    : BreedMechanicCandidateEvaluation.Reject("roublabot has no wall control payoff");
            }

            if (candidate.SpellId == PiegeMagnetique)
            {
                var magnetTrap = EvaluateMagnetTrapCandidate(ctx, candidate);
                ctx.Trace?.Info(
                    "RoublardMagnetTrap",
                    $"cell={candidate.CastCell?.Id ?? -1} accepted={magnetTrap.Accepted} reason={magnetTrap.Reason}");
                if (magnetTrap.Accepted)
                    return magnetTrap;
            }

            var target = candidate.Target ?? ctx.Enemies?.FirstOrDefault(enemy => enemy != null && enemy.IsAlive());
            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, target);
            var wallControl = RoublardWallControlGeometry.FindEnemyEntry(
                ctx,
                candidate.SpellId,
                candidate.CastCell,
                snapshot,
                candidate.MoveCell ?? ctx.Fighter.Cell);
            if (wallControl != null)
                target = wallControl.Target;

            var state = BuildState(ctx, target, snapshot);
            if (candidate.IsDamage
                && !RoublardDirectDamageEvaluator.HasReachableDominantDamage(ctx))
            {
                // The dominant spell was checked against the real damage zone,
                // history, friendly fire and special rules. If no dominant hit
                // is executable, keep a legal direct fallback available. Ranking
                // drops it only when a proven wall candidate is actually legal.
                candidate.AllowOffDominantElement = true;
            }
            var intent = BuildIntent(ctx, candidate, snapshot, wallControl);
            if (intent.Kind == RoublardMechanicIntentKind.Utility)
                return EvaluateUtilityCandidate(ctx, candidate);

            var decision = RoublardMechanicDecision.Evaluate(state, intent);
            var acceptedReason = decision.Accepted && wallControl != null
                ? wallControl.Reason
                : decision.Reason;
            var priority = decision.Accepted
                ? decision.Reason == "detonation lethal"
                    ? AdventurerCandidatePriority.Kill
                    : IsBombWallAction(candidate.SpellId)
                        ? AdventurerCandidatePriority.BombWall
                        : AdventurerCandidatePriority.None
                : AdventurerCandidatePriority.None;

            return decision.Accepted
                ? BreedMechanicCandidateEvaluation.Accept(
                    decision.Score
                    + (decision.Reason == "detonation lethal"
                        ? candidate.MovementCost == 0 ? 120 : -candidate.MovementCost * 30
                        : 0),
                    acceptedReason,
                    decision.Reason == "detonation lethal",
                    priority)
                : BreedMechanicCandidateEvaluation.Reject(decision.Reason);
        }

        /// <summary>
        /// Piege Magnetique is a delayed bomb-network payoff: the trap pulls a
        /// target onto its own cell, adds a combo to the owned bombs and
        /// detonates the bombs inside a three-cell ring. Arm it only when an
        /// actionable bomb and a pullable enemy share that ring. When the ring
        /// is empty the candidate falls back to the shared utility rules.
        /// </summary>
        private static BreedMechanicCandidateEvaluation EvaluateMagnetTrapCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (candidate.CastCell == null)
                return BreedMechanicCandidateEvaluation.Reject("magnet trap has no cast cell");

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, candidate.Target);
            if (snapshot.ScoreCellDanger(candidate.CastCell) >= 400)
                return BreedMechanicCandidateEvaluation.Reject("magnet trap cell sits inside the owned bomb zone");

            var trapPoint = new MapPoint(candidate.CastCell);
            var bombsInRing = snapshot.Bombs
                .Where(IsActionableBomb)
                .Where(bomb => bomb.Cell != null
                    && trapPoint.ManhattanDistanceTo(bomb.Position.Point) <= MagnetTrapDetonationRadius)
                .ToArray();
            if (bombsInRing.Length == 0)
                return BreedMechanicCandidateEvaluation.Reject("magnet trap has no bomb in the detonation ring");

            var enemiesInRing = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && trapPoint.ManhattanDistanceTo(enemy.Position.Point) <= SummonedBomb.ExplosionZone)
                .ToArray();
            var enemiesOnApproach = enemiesInRing.Length > 0
                || AdventurerZoneForecast.CountEnemiesAbleToEnterZone(
                    ctx,
                    trapPoint,
                    SummonedBomb.ExplosionZone) > 0;
            if (!enemiesOnApproach)
                return BreedMechanicCandidateEvaluation.Reject("magnet trap has no enemy on the approach lane");

            return BreedMechanicCandidateEvaluation.Accept(
                620d + (enemiesInRing.Length * 130d) + (bombsInRing.Length * 90d),
                "magnet trap arms a bomb detonation");
        }

        /// <summary>
        /// Ruse and the other Roublard side tools are not part of the bomb
        /// mechanic. The advisor has nothing to say about them, so they follow
        /// the shared utility rules like every other breed instead of being
        /// vetoed for not being a bomb action.
        /// </summary>
        private static BreedMechanicCandidateEvaluation EvaluateUtilityCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            // Piege Magnetique drags a bomb onto its own cell. Dropped next to
            // the network it slides a bomb into the Roublard and breaks the
            // wall, so utility never lands inside the owned bomb zone.
            if (candidate.CastCell != null
                && RoublardBombNetworkSnapshot.Snapshot
                    .Create(ctx, candidate.Target)
                    .ScoreCellDanger(candidate.CastCell) >= 400)
            {
                return BreedMechanicCandidateEvaluation.Reject(
                    "utility cell sits inside the owned bomb zone");
            }

            var payoff = AdventurerUtilityPayoffEvaluator.Instance.Evaluate(
                ctx,
                new AdventurerActions(ctx),
                candidate);

            return payoff.Allowed
                ? BreedMechanicCandidateEvaluation.Accept(
                    payoff.Score,
                    payoff.Reason ?? "utility payoff",
                    false,
                    AdventurerCandidatePriority.None)
                : BreedMechanicCandidateEvaluation.Reject(payoff.Reason);
        }

        public BreedMechanicMovementEvaluation EvaluateMovementCell(
            AdventurerContext ctx,
            Cell cell,
            FightActor target,
            bool postActionFlee)
        {
            if (ctx?.Fighter == null || cell == null)
                return BreedMechanicMovementEvaluation.Reject("roublard movement input missing");

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, target);
            var danger = snapshot.ScoreCellDanger(cell);
            // A bomb affects every cell up to ExplosionZone. The previous
            // threshold only rejected the bomb cell and its first ring, which
            // let the Roublard finish on the second ring and get hit when the
            // bomb took its autonomous turn.
            if (danger >= 400)
            {
                return BreedMechanicMovementEvaluation.Reject(
                    postActionFlee
                        ? "flee cell is inside the bomb danger zone"
                        : "route cell is inside the bomb danger zone");
            }

            if (ctx.Fighter.Cell != null
                && ctx.Fighter.Fight?.Map?.Cells != null
                && cell.Id != ctx.Fighter.Cell.Id
                && ctx.Fighter.MP > 0)
            {
                var pathfinder = new Pathfinder(
                    new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter));
                var path = pathfinder.FindPath(
                    ctx.Fighter.Cell.Id,
                    cell.Id,
                    false,
                    ctx.Fighter.MP);
                if (path != null
                    && !path.IsEmpty()
                    && path.EndCell?.Id == cell.Id
                    && RoublardAdventurerPolicy.MovementPathContainsBombHazard(
                        path.GetPath().Skip(1),
                        snapshot.ScoreCellDanger))
                {
                    return BreedMechanicMovementEvaluation.Reject(
                        postActionFlee
                            ? "flee path crosses the bomb danger zone"
                            : "route path crosses the bomb danger zone");
                }
            }

            return BreedMechanicMovementEvaluation.Accept(
                danger == 0 ? 80d : -danger * 0.2d,
                danger == 0 ? "route preserves the bomb network" : "route limits bomb danger");
        }

        private static BreedMechanicCandidateEvaluation EvaluateDetonationCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var bombs = ctx.Fighter.Bombs.Where(IsActionableBomb).ToArray();
            var selectedBomb = candidate.Target as SummonedBomb
                ?? bombs.FirstOrDefault(bomb => candidate.CastCell != null
                    && bomb.Cell.Id == candidate.CastCell.Id);
            if (selectedBomb == null)
                return BreedMechanicCandidateEvaluation.Reject("selected bomb is missing");

            if (!IsActionableBomb(selectedBomb))
                return BreedMechanicCandidateEvaluation.Reject("selected bomb cannot react");

            var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => new RoublardTacticalActorState
                {
                    Id = enemy.Id,
                    CellId = enemy.Cell.Id,
                    LifePoints = enemy.LifePoints,
                    ShieldPoints = enemy.Stats?.Shield?.TotalSafe ?? 0,
                    ExplosionDamageByBombId = bombs.ToDictionary(
                        bomb => (double)bomb.Id,
                        bomb => bomb.BuildExplosionDamageProfile(enemy))
                })
                .ToArray();
            var protectedActors = BuildProtectedActors(
                ctx,
                candidate.MoveCell ?? ctx.Fighter.Cell);
            // EstimateBestDirectDamage only reads casts that are legal from the
            // current cell, so it answers 0 as soon as the target needs a step.
            // Comparing a wall against 0 is what made the Roublard blow up a
            // network worth several turns for one weak explosion.
            var directTurnDamage = Math.Max(
                (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                    .Select(enemy => EstimateBestDirectDamage(ctx, enemy))
                    .DefaultIfEmpty(0)
                    .Max(),
                EstimateReachableDirectTurnDamage(ctx));
            var bestDirectTurnDamage = GetDetonationDamageBar(ctx, candidate, directTurnDamage);
            var evaluation = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = bombs.Select(ToTacticalBomb).ToArray(),
                    Enemies = enemies,
                    ProtectedActors = protectedActors
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.Detonation,
                    TargetBombId = selectedBomb.Id,
                    BestDirectTurnDamage = bestDirectTurnDamage
                });

            ctx.Trace.Info(
                "RoublardDetonation",
                $"target_bomb={selectedBomb.Id} reaction_bombs={string.Join(",", evaluation.ReactionBombIds)} "
                + $"enemies_hit={evaluation.ThreatenedEnemyIds.Length} estimated_damage={evaluation.EstimatedDamage} "
                + $"estimated_damage_max={evaluation.MaximumEstimatedDamage} "
                + $"best_direct_turn_damage={bestDirectTurnDamage} "
                + $"lethal={evaluation.IsLethal} protected_risk={evaluation.ProtectedActorAtRisk} "
                + $"reason={evaluation.Reason}");

            if (!evaluation.Accepted)
            {
                var freesStaleBombSlot = ShouldRecycleStaleBomb(
                    bombs.Length,
                    evaluation.ReactionBombIds.Length,
                    selectedBomb.Walls != null && selectedBomb.Walls.Count > 0,
                    evaluation.ProtectedActorAtRisk,
                    evaluation.ThreatenedEnemyIds.Length,
                    directTurnDamage);
                if (freesStaleBombSlot)
                {
                    ctx.Trace.Info(
                        "RoublardDetonation",
                        $"target_bomb={selectedBomb.Id} recovery=stale_slot active_bombs={bombs.Length} "
                        + "reason=detonation frees stale bomb slot");
                    return BreedMechanicCandidateEvaluation.Accept(
                        Math.Max(80d, 160d - candidate.MovementCost * 30d),
                        "detonation frees stale bomb slot");
                }

                return BreedMechanicCandidateEvaluation.Reject(evaluation.Reason);
            }

            var glyphPayoff = string.Equals(
                evaluation.Reason,
                "wall glyph detonation payoff",
                StringComparison.Ordinal);
            var payoffScore = evaluation.IsLethal
                ? 3000d
                : glyphPayoff
                    ? 2200d + evaluation.MinimumEstimatedDamage
                    : 1800d + evaluation.MinimumEstimatedDamage - bestDirectTurnDamage;
            return BreedMechanicCandidateEvaluation.Accept(
                payoffScore + (candidate.MovementCost == 0 ? 120 : -candidate.MovementCost * 30),
                evaluation.Reason,
                evaluation.IsLethal,
                evaluation.IsLethal
                    ? AdventurerCandidatePriority.Kill
                    : AdventurerCandidatePriority.BombWall);
        }

        internal static bool ShouldRecycleStaleBomb(
            int activeBombs,
            int reactionBombCount,
            bool selectedBombBuildsWall,
            bool protectedActorAtRisk,
            int threatenedEnemyCount,
            int reachableDirectTurnDamage)
        {
            // At the three-bomb cap an isolated bomb can permanently lock the
            // network even while the other two bombs still form a useful wall.
            // Recycle only that stale bomb when the reaction cannot hurt a
            // protected actor and there is no executable direct attack this
            // turn. Hitting an enemy must not veto recovery: at the bomb cap a
            // safe isolated non-wall bomb that deals non-lethal damage is an
            // even better slot-release than an empty blast. This remains a
            // recovery action, not a weaker alternative to real damage/payoff.
            return activeBombs >= 3
                && reactionBombCount == 1
                && !selectedBombBuildsWall
                && !protectedActorAtRisk
                && reachableDirectTurnDamage <= 0;
        }

        /// <summary>
        /// A bomb the Roublard can really act on this turn. Explode() returns
        /// immediately once a bomb has fired, a carried bomb has no cell on the
        /// board, and a bomb whose cell no longer holds it makes every cast
        /// resolve on an empty cell. All three burn AP for nothing.
        /// </summary>
        internal static bool IsActionableBomb(SummonedBomb bomb)
        {
            return bomb != null
                && bomb.IsAlive()
                && !bomb.Exploded
                && !bomb.IsCarried()
                && bomb.Cell != null
                && bomb.Fight != null
                && bomb.Fight.GetOneFighter(bomb.Cell) == bomb;
        }

        private static RoublardTacticalBombState ToTacticalBomb(SummonedBomb bomb)
        {
            return new RoublardTacticalBombState
            {
                Id = bomb.Id,
                FamilyId = bomb.MonsterBombTemplate?.Template?.Id ?? 0,
                BindingTemplateId = bomb.MonsterBombTemplate?.Id ?? 0,
                CellId = bomb.Cell.Id,
                ComboBonusPercent = bomb.DamageBonusPercent,
                IsCarried = bomb.IsCarried()
            };
        }

        internal static bool CanPayDisplacementAfterCost(AdventurerContext ctx, int spentAp)
        {
            if (ctx?.Fighter == null)
                return false;

            var remaining = ctx.Fighter.AP - Math.Max(0, spentAp);
            if (remaining <= 0)
                return false;

            var botte = ctx.Fighter.GetSpell(Botte);
            var aimantation = ctx.Fighter.GetSpell(Aimantation);
            return botte?.CurrentSpellLevel != null
                    && botte.CurrentSpellLevel.ApCost > 0
                    && botte.CurrentSpellLevel.ApCost <= remaining
                || aimantation?.CurrentSpellLevel != null
                    && aimantation.CurrentSpellLevel.ApCost > 0
                    && aimantation.CurrentSpellLevel.ApCost <= remaining;
        }

        internal static RoublardEntourloupePayoff EvaluateEntourloupeSwap(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var movedBomb = candidate?.Target as SummonedBomb;
            if (ctx?.Fighter?.Cell == null || movedBomb?.Cell == null)
            {
                return new RoublardEntourloupePayoff
                {
                    Accepted = false,
                    Kind = RoublardEntourloupePayoffKind.None,
                    Reason = "entourloupe has no tactical payoff"
                };
            }

            var casterCell = candidate.MoveCell ?? ctx.Fighter.Cell;
            var bombs = ctx.Fighter.Bombs
                .Where(IsActionableBomb)
                .ToArray();
            var entourloupeAp = (int)(ctx.Fighter.GetSpell(Entourloupe)?.CurrentSpellLevel?.ApCost ?? 3);
            var detonateur = ctx.Fighter.GetSpell(Detonateur);
            var detonateurAp = (int)(detonateur?.CurrentSpellLevel?.ApCost ?? 1);
            var remainingAfterSwap = ctx.Fighter.AP - Math.Max(0, candidate.ApCost > 0 ? candidate.ApCost : entourloupeAp);
            var canDetonate = detonateur?.CurrentSpellLevel != null
                && detonateurAp > 0
                && detonateurAp <= remainingAfterSwap;
            var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToArray();
            var directTurnDamage = Math.Max(
                enemies.Select(enemy => EstimateBestDirectDamage(ctx, enemy)).DefaultIfEmpty(0).Max(),
                EstimateReachableDirectTurnDamage(ctx));
            var casterNeedsEscape = ctx.Fighter.GetTackledMP() > 0
                || ctx.Fighter.GetTackledAP() > 0
                || enemies.Any(enemy =>
                    new MapPoint(casterCell).ManhattanDistanceTo(enemy.Position.Point) == 1)
                || EnemyIntentEstimator.EstimateThreat(ctx, ctx.Fighter).MaxSingleHit
                    >= ctx.Fighter.LifePoints;

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, enemies.FirstOrDefault());
            return RoublardTacticalEvaluator.EvaluateEntourloupe(new RoublardEntourloupeRequest
            {
                Bombs = bombs.Select(ToTacticalBomb).ToArray(),
                MovedBombId = movedBomb.Id,
                CasterCellId = casterCell.Id,
                BombCellId = movedBomb.Cell.Id,
                Enemies = enemies
                    .Select(enemy => new RoublardTacticalActorState
                    {
                        Id = enemy.Id,
                        CellId = enemy.Cell.Id,
                        LifePoints = enemy.LifePoints,
                        ShieldPoints = enemy.Stats?.Shield?.TotalSafe ?? 0,
                        ExplosionDamageByBombId = bombs.ToDictionary(
                            bomb => (double)bomb.Id,
                            bomb => bomb.BuildExplosionDamageProfile(enemy))
                    })
                    .ToArray(),
                ProtectedActorsAfterSwap = BuildProtectedActors(ctx, movedBomb.Cell),
                CanDetonateThisTurn = canDetonate,
                BestDirectTurnDamage = directTurnDamage,
                AvailableAp = ctx.Fighter.AP,
                EntourloupeApCost = entourloupeAp,
                DetonateurApCost = detonateurAp,
                FallbackDetonationDamage = snapshot.EstimatedDetonationDamage,
                CasterNeedsEscape = casterNeedsEscape
            });
        }

        private static RoublardTacticalActorState[] BuildEnemyActors(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => new RoublardTacticalActorState
                {
                    Id = enemy.Id,
                    CellId = enemy.Cell.Id,
                    LifePoints = enemy.LifePoints
                })
                .ToArray();
        }

        private static RoublardTacticalActorState[] BuildProtectedActors(
            AdventurerContext ctx,
            Cell projectedCasterCell)
        {
            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && !(ally is SummonedBomb)
                    && ally.Id != ctx.Fighter.Id)
                .Select(ally => new RoublardTacticalActorState
                {
                    Id = ally.Id,
                    CellId = ally.Cell.Id,
                    LifePoints = ally.LifePoints
                })
                .Concat(new[]
                {
                    new RoublardTacticalActorState
                    {
                        Id = ctx.Fighter.Id,
                        CellId = projectedCasterCell.Id,
                        LifePoints = ctx.Fighter.LifePoints
                    }
                })
                .ToArray();
        }

        public IEnumerable<short> GetForbiddenPathCells(IFight fight, CompanionActor fighter)
        {
            if (fight == null || fighter == null)
                return Enumerable.Empty<short>();

            var triggers = fight.GetTriggers().ToArray();
            var wallCells = triggers
                .OfType<Wall>()
                .Where(wall => wall?.Caster != null
                    && wall.CenterCell != null
                    && IsOwnedBombWallHazard(fighter.Id, wall.Caster.Id))
                .Select(wall => wall.CenterCell.Id);

            // Piege Magnetique is placed on the enemy approach lane. Walking
            // over it spends the trap on the Roublard itself, so its own cells
            // stay out of every route exactly like an owned bomb wall.
            var trapCells = triggers
                .OfType<Trap>()
                .Where(trap => trap?.Caster != null
                    && IsOwnedBombWallHazard(fighter.Id, trap.Caster.Id))
                .SelectMany(trap => trap.GetCells() ?? Enumerable.Empty<Cell>())
                .Where(cell => cell != null)
                .Select(cell => cell.Id);

            var bombExplosionCells = fighter.Bombs
                .Where(IsActionableBomb)
                .Where(bomb => bomb.Summoner != null)
                .SelectMany(bomb => fight.Map.Cells
                    .Where(cell => cell != null
                        && IsOwnedBombExplosionPathHazard(
                            fighter.Id,
                            bomb.Summoner.Id,
                            (int)bomb.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))))
                .Select(cell => cell.Id);

            return wallCells
                .Concat(trapCells)
                .Concat(bombExplosionCells)
                .Distinct()
                .ToArray();
        }

        internal static bool IsOwnedBombWallHazard(double fighterId, double wallCasterId)
        {
            return fighterId == wallCasterId;
        }

        internal static bool IsOwnedBombExplosionPathHazard(
            double fighterId,
            double bombSummonerId,
            int distance)
        {
            return fighterId == bombSummonerId
                && distance <= SummonedBomb.ExplosionZone;
        }

        private static RoublardTacticalState BuildState(
            AdventurerContext ctx,
            FightActor target,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            var hasConcreteWallControl = HasConcreteWallControl(ctx);
            return new RoublardTacticalState
            {
                ActiveBombs = snapshot.ActiveBombs,
                LinkedBombPairs = snapshot.LinkedPairs,
                ExploitableEntryCells = snapshot.EntryCells.Length,
                // Proximity to a wall is not enough. Only keep the setup
                // preference when Botte/Aimantation can really move an enemy
                // through that wall in the current runtime state.
                MovableEnemies = hasConcreteWallControl ? snapshot.MovableEnemies.Length : 0,
                ThreatenedBombs = snapshot.ThreatenedBombs,
                PreservationValue = snapshot.PreservationValue,
                ImmediateExplosionValue = snapshot.ImmediateExplosionValue,
                WallCanStillBeExploited = snapshot.WallCanStillBeExploited,
                AvailableAp = ctx.Fighter.AP,
                AvailableMp = ctx.Fighter.MP,
                CanImproveNetwork = snapshot.ActiveBombs < 3 && HasAvailableBombSpell(ctx),
                RebuildingNetwork = snapshot.ActiveBombs == 0
                    || !snapshot.WallCanStillBeExploited
                    || snapshot.ThreatenedBombs > 0,
                BestDirectDamage = EstimateBestDirectDamage(ctx, target),
                SelfOrAllyInWall = IsSelfOrAllyInWall(ctx, snapshot),
                SelfOrAllyInBlast = IsSelfOrAllyInBlast(ctx, snapshot)
            };
        }

        private static bool HasConcreteWallControl(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Spells == null)
                return false;

            return HasConcreteWallControl(ctx, Botte)
                || HasConcreteWallControl(ctx, Aimantation);
        }

        private static bool HasConcreteWallControl(AdventurerContext ctx, int spellId)
        {
            var spell = ctx.Fighter.GetSpell(spellId);
            return spell != null
                && spell.CurrentSpellLevel != null
                && spell.CurrentSpellLevel.ApCost <= ctx.Fighter.AP
                && RoublardWallControlGeometry.SelectEnemyEntryCells(ctx, spellId).Any();
        }

        private static RoublardMechanicIntent BuildIntent(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            RoublardWallControlPlan wallControl)
        {
            var kind = SelectIntentKind(ctx, candidate, wallControl);
            var target = wallControl != null ? wallControl.Target : candidate.Target;
            var destination = wallControl != null ? wallControl.Destination : FindDestination(ctx, candidate);
            var before = snapshot.PreservationValue;
            var after = before;
            var observable = candidate.CastCell != null || candidate.Target != null;

            if (kind == RoublardMechanicIntentKind.PlaceBomb)
            {
                after = snapshot.ScoreBombPlacement(candidate.CastCell, GetBombMonsterId(candidate.SpellId));
            }
            else if (kind == RoublardMechanicIntentKind.MoveEnemy
                || kind == RoublardMechanicIntentKind.MoveBomb)
            {
                var targetCell = target?.Cell;
                if (wallControl != null)
                {
                    before = snapshot.ScoreCellDanger(targetCell);
                    after = wallControl.ProjectedDangerAfter;
                    observable = wallControl.MovesEnemy || wallControl.MovesBombs;
                }
                else if (kind == RoublardMechanicIntentKind.MoveBomb && target is SummonedBomb)
                {
                    before = snapshot.PreservationValue;
                    after = snapshot.ScoreBombMove((SummonedBomb)target, destination);
                }
                else
                {
                    before = snapshot.ScoreCellDanger(targetCell);
                    after = snapshot.ScoreCellDanger(destination);
                }
                if (wallControl == null)
                    observable = targetCell != null && destination != null && targetCell.Id != destination.Id;
            }
            else if (kind == RoublardMechanicIntentKind.ProtectBomb)
            {
                after = before + ProtectionGain(snapshot, candidate);
                observable = candidate.Target is SummonedBomb && after > before;
            }

            var threatened = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && snapshot.ScoreCellDanger(enemy.Cell) >= 400)
                .ToArray();
            var enemiesOnGlyph = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && snapshot.WallCells.Any(wall => wall != null && wall.Id == enemy.Cell.Id)
                    && snapshot.Bombs.Any(bomb => bomb != null
                        && bomb.Cell != null
                        && bomb.Position.Point.ManhattanDistanceTo(enemy.Position.Point)
                            <= SummonedBomb.ExplosionZone));

            if (kind == RoublardMechanicIntentKind.Detonate)
                observable = candidate.Target is SummonedBomb
                    && snapshot.ActiveBombs > 0
                    && snapshot.EstimatedDetonationDamage > 0;
            else if (kind == RoublardMechanicIntentKind.DirectDamage)
                observable = candidate.EstimatedDamage > 0 && candidate.Target != null;

            var projectedFollowUpDamage = wallControl != null
                ? snapshot.EstimatedDetonationDamage
                : EstimateProjectedFollowUpDamage(snapshot, kind, destination, after, before);
            var projectedBombThreatened = kind == RoublardMechanicIntentKind.PlaceBomb
                && IsBombThreatenedNextTurn(ctx, candidate.CastCell);
            var projectedSelfOrAllyInBlast = kind == RoublardMechanicIntentKind.PlaceBomb
                && WouldPlaceBombThroughSelfOrAlly(
                    ctx,
                    candidate,
                    GetBombMonsterId(candidate.SpellId));

            if (kind == RoublardMechanicIntentKind.Detonate)
            {
                ctx.Trace.Info(
                    "RoublardDetonation",
                    $"enemies_hit={threatened.Length} estimated_damage={snapshot.EstimatedDetonationDamage} "
                    + $"lowest_enemy_life={threatened.Select(enemy => enemy.LifePoints).DefaultIfEmpty(0).Min()}");
            }

            return new RoublardMechanicIntent
            {
                Kind = kind,
                SpellId = candidate.SpellId,
                ApCost = candidate.ApCost,
                MpCost = candidate.MovementCost,
                EnemiesHit = kind == RoublardMechanicIntentKind.Detonate ? threatened.Length : 0,
                EnemiesOnGlyph = kind == RoublardMechanicIntentKind.Detonate ? enemiesOnGlyph : 0,
                EstimatedDamage = kind == RoublardMechanicIntentKind.Detonate
                    ? snapshot.EstimatedDetonationDamage
                    : candidate.EstimatedDamage,
                LowestEnemyLife = kind == RoublardMechanicIntentKind.Detonate
                    ? threatened.Select(enemy => enemy.LifePoints).DefaultIfEmpty(0).Min()
                    : target?.LifePoints ?? candidate.TargetLifePoints,
                DangerBefore = before,
                DangerAfter = after,
                HasLineOfSight = true,
                DestinationIsLegal = kind != RoublardMechanicIntentKind.MoveEnemy
                    && kind != RoublardMechanicIntentKind.MoveBomb
                    || destination != null
                    // A damage+movement spell remains legal when only its
                    // optional displacement has no useful destination.
                    || kind == RoublardMechanicIntentKind.MoveEnemy
                    && candidate.EstimatedDamage > 0,
                ObservableEffect = observable,
                ProjectedBombThreatened = projectedBombThreatened,
                ProjectedSelfOrAllyInBlast = projectedSelfOrAllyInBlast,
                ProjectedFollowUpDamage = projectedFollowUpDamage,
                BreaksEnemyContact = kind == RoublardMechanicIntentKind.MoveEnemy
                    && candidate.SpellId == Botte
                    && (wallControl == null || wallControl.MovesEnemy)
                    && target != null
                    && ctx.Fighter.Cell != null
                    && target.Cell != null
                    && destination != null
                    && new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(target.Position.Point) == 1
                    && new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(new MapPoint(destination)) > 1,
                CrossesOrBreaksWall = kind == RoublardMechanicIntentKind.MoveBomb
                    && target is SummonedBomb
                    && (((SummonedBomb)target).Walls.Count > 0
                            && (after <= before
                            || (candidate.SpellId != Entourloupe
                                && IsSelfOrAllyInBlast(ctx, snapshot, target as SummonedBomb))))
                    || kind == RoublardMechanicIntentKind.PlaceBomb
                    && candidate.CastCell != null
                    && candidate.MoveCell != null
                    && new MapPoint(candidate.CastCell).ManhattanDistanceTo(new MapPoint(candidate.MoveCell)) <= SummonedBomb.ExplosionZone,
                // Entourloupe swaps the Roublard with the bomb. Comparing the
                // bomb destination with the Roublard's pre-swap position is a
                // false safety failure: both actors exchange those positions.
                ImprovesBlastSafety = kind != RoublardMechanicIntentKind.MoveBomb
                    || candidate.SpellId == Entourloupe
                    || IsBombMoveSafer(ctx, target as SummonedBomb, destination)
            };
        }

        private static bool IsBombMoveSafer(
            AdventurerContext ctx,
            SummonedBomb bomb,
            Cell destination)
        {
            if (ctx?.Fighter == null || bomb?.Cell == null || destination == null)
                return false;

            var actors = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null)
                .Concat(new[] { ctx.Fighter });

            return actors.All(actor =>
                new MapPoint(destination).ManhattanDistanceTo(actor.Position.Point)
                > bomb.Position.Point.ManhattanDistanceTo(actor.Position.Point));
        }

        private static int EstimateProjectedFollowUpDamage(
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            RoublardMechanicIntentKind kind,
            Cell destination,
            int after,
            int before)
        {
            if (snapshot == null || destination == null)
                return 0;

            if (kind == RoublardMechanicIntentKind.MoveEnemy
                && snapshot.ScoreCellDanger(destination) >= 500)
            {
                return snapshot.EstimatedDetonationDamage;
            }

            if ((kind == RoublardMechanicIntentKind.PlaceBomb
                    || kind == RoublardMechanicIntentKind.MoveBomb)
                && after > before + 300)
            {
                return snapshot.EstimatedDetonationDamage;
            }

            return 0;
        }

        private static bool IsBombThreatenedNextTurn(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && enemy.AP > 0
                && point.ManhattanDistanceTo(enemy.Position.Point) <= Math.Max(1, enemy.MP) + 1);
        }

        private static int EstimateBestDirectDamage(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter?.Spells == null || target == null)
                return 0;

            var actions = new AdventurerActions(ctx);
            var best = 0;
            foreach (var spell in ctx.Fighter.Spells.Values)
            {
                if (spell == null || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                    continue;

                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (semantic == null || !AdventurerActions.IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;

                if (semantic.PrimaryElement.HasValue
                    && ctx.DominantElement != AdventurerElement.Unknown
                    && ctx.DominantElement != AdventurerElement.Neutral
                    && AdventurerElementResolver.FromElementType(semantic.PrimaryElement.Value) != ctx.DominantElement)
                {
                    continue;
                }

                if (actions.FindCastPlan(spell.Id, target) == null)
                    continue;

                var apCost = Math.Max(1, (int)spell.CurrentSpellLevel.ApCost);
                var castCount = ctx.Fighter.AP / apCost;
                var castsThisRound = CountCastsThisRound(ctx.Fighter, spell.Id, null);
                var castsOnTarget = CountCastsThisRound(ctx.Fighter, spell.Id, target);
                if (spell.CurrentSpellLevel.MaxCastPerTurn > 0)
                {
                    castCount = Math.Min(
                        castCount,
                        Math.Max(0, (int)spell.CurrentSpellLevel.MaxCastPerTurn - castsThisRound));
                }
                if (spell.CurrentSpellLevel.MaxCastPerTarget > 0)
                {
                    castCount = Math.Min(
                        castCount,
                        Math.Max(0, (int)spell.CurrentSpellLevel.MaxCastPerTarget - castsOnTarget));
                }

                var damage = AdventurerDamageEstimator.Estimate(semantic, ctx.Fighter, target);
                best = Math.Max(best, damage * castCount);
            }

            return best;
        }

        /// <summary>
        /// Damage a detonation has to beat before it is worth casting.
        /// A standing wall is kept until the enemy stands on a glyph+blast
        /// cell or the explosion is lethal. Direct damage is the fallback
        /// only after that wall is gone.
        /// </summary>
        private static int GetDetonationDamageBar(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            int directTurnDamage)
        {
            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            var enemyOnGlyphAndBlast = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && snapshot.WallCells.Any(wall => wall != null && wall.Id == enemy.Cell.Id)
                    && snapshot.Bombs.Any(bomb => bomb != null
                        && bomb.Cell != null
                        && bomb.Position.Point.ManhattanDistanceTo(enemy.Position.Point)
                            <= SummonedBomb.ExplosionZone));
            if (enemyOnGlyphAndBlast)
                return 0;

            if (snapshot.WallCells != null && snapshot.WallCells.Length > 0)
                return PreservedWallDetonationBar;

            var availableAp = Math.Max(1, ctx.Fighter.AP);
            var detonationApCost = Math.Max(1, Math.Min(candidate.ApCost, availableAp));
            return (int)(directTurnDamage * (detonationApCost / (double)availableAp));
        }

        /// <summary>
        /// Best direct damage the Roublard can still produce this turn, moves
        /// included. Used to price a detonation against a normal attack round.
        /// </summary>
        private static int EstimateReachableDirectTurnDamage(AdventurerContext ctx)
        {
            var choice = new AdventurerActions(ctx).FindBestLegalDirectDamageOpportunity();
            if (choice?.Spell?.CurrentSpellLevel == null || choice.EstimatedDamage <= 0)
                return 0;

            var apCost = Math.Max(1, (int)choice.Spell.CurrentSpellLevel.ApCost);
            var casts = Math.Max(1, ctx.Fighter.AP / apCost);
            if (choice.Spell.CurrentSpellLevel.MaxCastPerTurn > 0)
            {
                casts = Math.Min(
                    casts,
                    Math.Max(
                        1,
                        (int)choice.Spell.CurrentSpellLevel.MaxCastPerTurn
                            - CountCastsThisRound(ctx.Fighter, choice.Spell.Id, null)));
            }

            return choice.EstimatedDamage * casts;
        }

        private static int CountCastsThisRound(FightActor fighter, int spellId, FightActor target)
        {
            if (fighter?.SpellHistory == null || fighter.Fight?.TimeLine == null)
                return 0;

            var round = fighter.Fight.TimeLine.RoundNumber;
            return fighter.SpellHistory.GetEntries(entry => entry?.Spell != null
                    && entry.Spell.SpellId == spellId
                    && entry.CastRound == round
                    && (target == null || entry.Target == target))
                .Count();
        }

        private static RoublardMechanicIntentKind SelectIntentKind(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            RoublardWallControlPlan wallControl)
        {
            if (candidate.SpellId == Detonateur || candidate.SpellId == Etoupille)
                return RoublardMechanicIntentKind.Detonate;
            if (IsBombSpell(candidate.SpellId))
                return RoublardMechanicIntentKind.PlaceBomb;
            if (candidate.SpellId == Botte || candidate.SpellId == Aimantation)
            {
                return wallControl != null
                    || candidate.SpellId == Botte
                    && candidate.Target != null
                    && ctx?.Fighter?.Cell != null
                    && candidate.Target.Team != ctx.Fighter.Team
                    && candidate.Target.Cell != null
                    && new MapPoint(ctx.Fighter.Cell).ManhattanDistanceTo(candidate.Target.Position.Point) == 1
                    ? RoublardMechanicIntentKind.MoveEnemy
                    : RoublardMechanicIntentKind.Utility;
            }
            if (candidate.SpellId == Entourloupe)
            {
                if (candidate.Target is SummonedBomb)
                    return RoublardMechanicIntentKind.MoveBomb;

                return candidate.Target != null
                    && ctx?.Fighter != null
                    && candidate.Target.Team != ctx.Fighter.Team
                    ? RoublardMechanicIntentKind.MoveEnemy
                    : RoublardMechanicIntentKind.Utility;
            }
            if ((candidate.SpellId == Recel || candidate.SpellId == Mitraille)
                && candidate.Target != null
                && ctx?.Fighter != null
                && candidate.Target.Team != ctx.Fighter.Team)
            {
                return RoublardMechanicIntentKind.MoveEnemy;
            }
            if (candidate.SpellId == Remission
                || candidate.SpellId == Poudre
                || candidate.SpellId == DernierSouffle
                || candidate.SpellId == Kaboom
                || candidate.SpellId == Plombage)
            {
                return RoublardMechanicIntentKind.ProtectBomb;
            }
            if (candidate.IsDamage && candidate.EstimatedDamage > 0)
                return RoublardMechanicIntentKind.DirectDamage;
            return RoublardMechanicIntentKind.Utility;
        }

        private static Cell FindDestination(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter?.Fight?.Map?.Cells == null || candidate?.Target?.Cell == null)
                return null;

            if (candidate.SpellId == Entourloupe)
                return ctx.Fighter.Cell;

            var targetPoint = candidate.Target.Position.Point;
            var casterPoint = candidate.MoveCell != null
                ? new MapPoint(candidate.MoveCell)
                : ctx.Fighter.Position.Point;
            if ((candidate.SpellId == Recel || candidate.SpellId == Mitraille)
                && !IsLinePlacementAllowed(targetPoint, casterPoint))
            {
                return null;
            }

            var pull = candidate.SpellId == Aimantation || candidate.SpellId == Recel;
            var direction = pull
                ? targetPoint.OrientationTo(casterPoint, false)
                : casterPoint.OrientationTo(targetPoint, false);
            var maximumDistance = pull
                ? candidate.Target is SummonedBomb ? 5 : candidate.SpellId == Recel ? 2 : 1
                : candidate.Target is SummonedBomb ? 6 : candidate.SpellId == Botte ? 1 : candidate.SpellId == Mitraille ? 3 : 3;
            var current = targetPoint;

            for (var step = 0; step < maximumDistance; step++)
            {
                var next = current.GetNearestCellInDirection(direction);
                if (next == null || next.CellId < 0 || next.CellId >= ctx.Fighter.Fight.Map.Cells.Length)
                    break;

                var cell = ctx.Fighter.Fight.Map.Cells[next.CellId];
                if (cell == null
                    || !cell.Walkable
                    || cell.NonWalkableDuringFight
                    || (ctx.Fighter.Fight.GetOneFighter(cell) != null && cell.Id != candidate.Target.Cell.Id))
                {
                    break;
                }

                current = next;
                if (pull && current.ManhattanDistanceTo(casterPoint) <= 1)
                    break;
            }

            return current.CellId == candidate.Target.Cell.Id
                ? null
                : ctx.Fighter.Fight.Map.Cells[current.CellId];
        }

        internal static bool IsLinePlacementAllowed(MapPoint targetPoint, MapPoint casterPoint)
        {
            return targetPoint != null
                && casterPoint != null
                && targetPoint.IsOnSameLine(casterPoint);
        }

        private static int ProtectionGain(
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            AdventurerCandidate candidate)
        {
            // A bomb only pays its buff back when it will really explode on
            // someone: either the network is already wired into a wall, or an
            // enemy is standing in the blast, or the bomb is about to be lost.
            var networkWillPayOff = snapshot.LinkedPairs > 0
                || snapshot.ThreatenedEnemies > 0;

            if (candidate.SpellId == Poudre)
                return snapshot.ThreatenedBombs > 0
                    ? 180 + (snapshot.LinkedPairs * 80)
                    : networkWillPayOff ? 120 : 0;
            if (candidate.SpellId == Remission)
                return snapshot.ThreatenedBombs > 0 ? 160 : 0;
            if (candidate.SpellId == DernierSouffle)
                return snapshot.ImmediateExplosionValue >= snapshot.PreservationValue ? 240 : 0;
            if (candidate.SpellId == Kaboom)
                return snapshot.ThreatenedEnemies > 0 ? 120 : 0;
            // Plombage raises the damage the network will deal, but only
            // while the bombs are going to be used.
            if (candidate.SpellId == Plombage)
                return networkWillPayOff ? 140 : 0;
            return 0;
        }

        private static bool HasAvailablePlacementSpell(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Spells == null)
                return false;

            var ids = new[] { Botte, Aimantation, Entourloupe };
            return ids.Any(id => ctx.Fighter.Spells.ContainsKey(id)
                && ctx.Fighter.Spells[id]?.CurrentSpellLevel != null
                && ctx.Fighter.Spells[id].CurrentSpellLevel.ApCost <= ctx.Fighter.AP);
        }

        private static bool HasAvailableBombSpell(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Spells == null)
                return false;

            var ids = new[] { 13444, 13471, 13435, 13474, 13436, 13478, 13491, 13486 };
            return ids.Any(id => ctx.Fighter.Spells.ContainsKey(id)
                && ctx.Fighter.Spells[id]?.CurrentSpellLevel != null
                && ctx.Fighter.Spells[id].CurrentSpellLevel.ApCost <= ctx.Fighter.AP);
        }

        private static bool IsSelfOrAllyInWall(
            AdventurerContext ctx,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            if (ctx?.Fighter?.Cell == null || snapshot?.WallCells == null)
                return false;

            var wallIds = snapshot.WallCells.Select(cell => cell.Id).ToArray();
            return wallIds.Contains(ctx.Fighter.Cell.Id)
                || (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Any(ally => ally != null && ally.IsAlive() && ally.Cell != null && wallIds.Contains(ally.Cell.Id));
        }

        private static bool WouldPlaceBombThroughSelfOrAlly(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            int? monsterId)
        {
            if (ctx?.Fighter == null
                || candidate?.CastCell == null
                || !monsterId.HasValue)
            {
                return false;
            }

            var placedBomb = new MapPoint(candidate.CastCell);
            var finalCasterCell = candidate.MoveCell ?? ctx.Fighter.Cell;
            var protectedCells = new[] { finalCasterCell }
                .Concat((ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && ally.Cell != null
                        && !(ally is SummonedBomb))
                    .Select(ally => ally.Cell))
                .Where(cell => cell != null)
                .Select(cell => cell.Id)
                .Distinct()
                .ToArray();

            var existingBombCells = ctx.Fighter.Bombs
                .Where(bomb => bomb != null
                    && bomb.IsAlive()
                    && bomb.Cell != null
                    && bomb.MonsterBombTemplate?.Template?.Id == monsterId.Value)
                .Select(bomb => bomb.Position.Point);

            return WouldBombPlacementThreatenCells(
                placedBomb,
                existingBombCells,
                protectedCells.Select(cellId => new MapPoint((short)cellId)));
        }

        internal static bool WouldBombPlacementThreatenCells(
            MapPoint placedBomb,
            IEnumerable<MapPoint> existingBombs,
            IEnumerable<MapPoint> protectedCells)
        {
            if (placedBomb == null || protectedCells == null)
                return false;

            var protectedPoints = protectedCells.Where(cell => cell != null).ToArray();
            if (protectedPoints.Any(cell =>
                placedBomb.ManhattanDistanceTo(cell) <= SummonedBomb.ExplosionZone))
            {
                return true;
            }

            return (existingBombs ?? Enumerable.Empty<MapPoint>())
                .Where(bomb => bomb != null)
                .Any(bomb => placedBomb
                    .GetCellsOnLineBetween(bomb)
                    .Any(point => point != null && protectedPoints.Any(cell => cell.CellId == point.CellId)));
        }

        internal static bool WouldDetonationThreatenCell(MapPoint bombCell, MapPoint protectedCell)
        {
            return bombCell != null
                && protectedCell != null
                && bombCell.ManhattanDistanceTo(protectedCell) <= SummonedBomb.ExplosionZone;
        }

        private static bool WouldDetonationThreatenAnyProtectedCell(
            AdventurerContext ctx,
            Cell projectedCasterCell)
        {
            if (ctx?.Fighter == null || projectedCasterCell == null)
                return false;

            var protectedCells = new[] { projectedCasterCell }
                .Concat((ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && ally.Cell != null
                        && !(ally is SummonedBomb))
                    .Select(ally => ally.Cell))
                .Where(cell => cell != null)
                .Select(cell => new MapPoint(cell))
                .ToArray();

            return ctx.Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .Select(bomb => new MapPoint(bomb.Cell))
                .Any(bombCell => protectedCells.Any(protectedCell =>
                    WouldDetonationThreatenCell(bombCell, protectedCell)));
        }

        private static bool IsSelfOrAllyInBlast(
            AdventurerContext ctx,
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            SummonedBomb selectedBomb = null)
        {
            if (ctx?.Fighter?.Cell == null || snapshot?.Bombs == null)
                return false;

            var bombs = selectedBomb == null
                ? snapshot.Bombs
                : new[] { selectedBomb };

            bool InBlast(FightActor actor)
            {
                return actor != null
                    && !(actor is SummonedBomb)
                    && actor.IsAlive()
                    && actor.Cell != null
                    && bombs.Any(bomb => bomb != null
                        && bomb.Position != null
                        && bomb.Position.Point.ManhattanDistanceTo(actor.Position.Point) <= SummonedBomb.ExplosionZone);
            }

            return InBlast(ctx.Fighter)
                || (ctx.Allies ?? Enumerable.Empty<FightActor>()).Any(InBlast);
        }

        private static bool IsBombSpell(int spellId)
        {
            return spellId == 13444 || spellId == 13471
                || spellId == 13435 || spellId == 13474
                || spellId == 13436 || spellId == 13478
                || spellId == 13491 || spellId == 13486;
        }

        private static bool IsBombWallAction(int spellId)
        {
            return IsBombSpell(spellId)
                || spellId == Detonateur
                || spellId == Etoupille
                || spellId == Botte
                || spellId == Aimantation
                || spellId == Entourloupe
                || spellId == Recel
                || spellId == Mitraille
                || spellId == Poudre
                || spellId == Remission
                || spellId == DernierSouffle
                || spellId == Kaboom;
        }

        private static int? GetBombMonsterId(int spellId)
        {
            switch (spellId)
            {
                case 13444:
                case 13471:
                    return (int)MonsterIdEnum.EXPLOBOMBE;
                case 13435:
                case 13474:
                    return (int)MonsterIdEnum.TORNABOMBE;
                case 13436:
                case 13478:
                    return (int)MonsterIdEnum.BOMBE_A_EAU;
                case 13491:
                case 13486:
                    return (int)MonsterIdEnum.SISMOBOMBE;
                default:
                    return null;
            }
        }

        private static int? GetBombBindingTemplateId(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var spell = candidate?.Spell ?? ctx?.Fighter?.GetSpell(candidate?.SpellId ?? 0);
            var summonEffect = spell?.CurrentSpellLevel?.Effects
                .OfType<EffectDice>()
                .FirstOrDefault(effect => effect.EffectId == EffectsEnum.Effect_SummonsBomb);
            if (summonEffect == null)
                return null;

            return MonsterManager.Instance
                .GetMonsterGrade(summonEffect.DiceNum, summonEffect.DiceFace)
                ?.Id;
        }

        private sealed class WallPreparationCandidate
        {
            public RoublardWallPreparationOption Option { get; set; }

            public Cell Cell { get; set; }

            public RoublardWallControlPlan Control { get; set; }

            public int SpellId { get; set; }
        }
    }

    internal sealed class RoublardWallControlPlan
    {
        public FightActor Target { get; set; }

        public Cell Destination { get; set; }

        public bool MovesEnemy { get; set; }

        public bool MovesBombs { get; set; }

        public int ProjectedDangerAfter { get; set; }

        public string Reason { get; set; }
    }

    // Botte and Aimantation are not single-target moves. Their reference point
    // is the cast cell, and every entity in the cross is moved from or toward it.
    internal static class RoublardWallControlGeometry
    {
        private const int Botte = 13434;
        private const int Aimantation = 13437;

        public static IEnumerable<Cell> SelectEnemyEntryCells(AdventurerContext ctx, int spellId)
        {
            if (ctx?.Fighter?.Fight?.Map?.Cells == null)
                return Enumerable.Empty<Cell>();

            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
            return EnumerateWallControlCenters(ctx, spellId, snapshot)
                .Where(cell => FindEnemyEntry(ctx, spellId, cell, snapshot) != null)
                .ToArray();
        }

        internal static IEnumerable<Cell> EnumerateWallControlCenters(
            AdventurerContext ctx,
            int spellId,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            var fight = ctx?.Fighter?.Fight;
            if (fight?.Map?.Cells == null)
                yield break;

            var seen = new HashSet<short>();
            foreach (var cell in CollectWallControlCenterCells(ctx, snapshot))
            {
                if (cell == null || !seen.Add(cell.Id))
                    continue;
                if (spellId == Aimantation && fight.GetOneFighter(cell) == null)
                    continue;
                yield return cell;
            }
        }

        private static IEnumerable<Cell> CollectWallControlCenterCells(
            AdventurerContext ctx,
            RoublardBombNetworkSnapshot.Snapshot snapshot)
        {
            var fight = ctx.Fighter.Fight;
            if (snapshot?.Bombs != null)
            {
                foreach (var bomb in snapshot.Bombs)
                {
                    if (bomb?.Cell != null)
                        yield return bomb.Cell;
                }
            }

            if (snapshot?.WallCells != null)
            {
                foreach (var wall in snapshot.WallCells)
                {
                    if (wall == null)
                        continue;
                    yield return wall;
                    foreach (var adjacent in CellsAdjacentTo(fight, wall))
                        yield return adjacent;
                }
            }

            foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null))
            {
                yield return enemy.Cell;
                foreach (var adjacent in CellsAdjacentTo(fight, enemy.Cell))
                    yield return adjacent;
            }
        }

        private static IEnumerable<Cell> CellsAdjacentTo(IFight fight, Cell cell)
        {
            if (fight?.Map?.Cells == null || cell == null)
                yield break;

            foreach (var point in new MapPoint(cell).GetAdjacentCells())
            {
                if (point == null
                    || point.CellId < 0
                    || point.CellId >= fight.Map.Cells.Length)
                {
                    continue;
                }

                var adjacent = fight.Map.Cells[point.CellId];
                if (adjacent != null)
                    yield return adjacent;
            }
        }

        public static RoublardWallControlPlan FindEnemyEntry(
            AdventurerContext ctx,
            int spellId,
            Cell center,
            RoublardBombNetworkSnapshot.Snapshot snapshot,
            Cell projectedCasterCell = null)
        {
            if ((spellId != Botte && spellId != Aimantation)
                || ctx?.Fighter?.Fight?.Map?.Cells == null
                || center == null
                || snapshot?.WallCells == null
                || snapshot.WallCells.Length == 0)
            {
                return null;
            }

            var maxRadius = GetMovementRadius(ctx, spellId);
            var centerPoint = new MapPoint(center);
            var projected = snapshot.Bombs
                .Where(bomb => bomb?.Cell != null)
                .Select(bomb => new ProjectedBomb
                {
                    Bomb = bomb,
                    Cell = ProjectBombCell(ctx.Fighter, spellId, center, bomb)
                })
                .ToArray();
            if (projected.Any(entry => entry.Cell == null)
                || projected.Select(entry => entry.Cell.Id).Distinct().Count() != projected.Length)
            {
                return null;
            }

            var tacticalSafety = RoublardTacticalEvaluator.Evaluate(
                new RoublardTacticalSnapshot
                {
                    Bombs = snapshot.Bombs
                        .Select(bomb => ToTacticalBomb(bomb))
                        .ToArray(),
                    ProtectedActors = BuildProtectedActors(ctx, projectedCasterCell)
                },
                new RoublardTacticalProposal
                {
                    Kind = RoublardTacticalActionKind.WallControl,
                    ProjectedBombs = projected
                        .Select(entry => ToTacticalBomb(entry.Bomb, entry.Cell))
                        .ToArray()
                });
            if (!tacticalSafety.Accepted)
                return null;

            var wallIds = new HashSet<short>(tacticalSafety.ProjectedWallCellIds);
            var bombsMoved = projected.Any(entry => entry.Cell.Id != entry.Bomb.Cell.Id);
            var projectedTactical = projected
                .Select(entry => ToTacticalBomb(entry.Bomb, entry.Cell))
                .ToArray();
            RoublardWallControlPlan bestPlan = null;
            var bestScore = 0;
            foreach (var enemy in (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && actor.Cell != null)
                .OrderBy(actor => actor.Id))
            {
                var enemyPoint = enemy.Position.Point;
                var distance = enemyPoint.ManhattanDistanceTo(centerPoint);
                if (distance > 0 && distance <= maxRadius && enemyPoint.IsOnSameLine(centerPoint))
                {
                    var direction = spellId == Botte
                        ? centerPoint.OrientationTo(enemyPoint, false)
                        : enemyPoint.OrientationTo(centerPoint, false);
                    var destinationPoint = enemyPoint.GetNearestCellInDirection(direction);
                    if (destinationPoint != null
                        && destinationPoint.CellId >= 0
                        && destinationPoint.CellId < ctx.Fighter.Fight.Map.Cells.Length)
                    {
                        var destination = ctx.Fighter.Fight.Map.Cells[destinationPoint.CellId];
                        if (destination != null
                            && ctx.Fighter.Fight.IsCellFree(destination)
                            && wallIds.Contains(destination.Id))
                        {
                            var dualHit = RoublardTacticalEvaluator.IsGlyphAndDetonationCell(
                                destination.Id,
                                wallIds,
                                projectedTactical);
                            ConsiderWallControlPlan(
                                ref bestPlan,
                                ref bestScore,
                                new RoublardWallControlPlan
                                {
                                    Target = enemy,
                                    Destination = destination,
                                    MovesEnemy = true,
                                    MovesBombs = bombsMoved,
                                    ProjectedDangerAfter = Math.Max(800, snapshot.ScoreCellDanger(destination) + 600),
                                    Reason = "enemy_into_wall"
                                },
                                RoublardTacticalEvaluator.ScoreWallControlPlan("enemy_into_wall", dualHit));
                        }
                    }
                }

                if (bombsMoved && wallIds.Contains(enemy.Cell.Id))
                {
                    var dualHit = RoublardTacticalEvaluator.IsGlyphAndDetonationCell(
                        enemy.Cell.Id,
                        wallIds,
                        projectedTactical);
                    ConsiderWallControlPlan(
                        ref bestPlan,
                        ref bestScore,
                        new RoublardWallControlPlan
                        {
                            Target = enemy,
                            Destination = enemy.Cell,
                            MovesEnemy = false,
                            MovesBombs = true,
                            ProjectedDangerAfter = Math.Max(800, snapshot.ScoreCellDanger(enemy.Cell) + 600),
                            Reason = "wall_into_enemy"
                        },
                        RoublardTacticalEvaluator.ScoreWallControlPlan("wall_into_enemy", dualHit));
                }

                var currentWallDistance = snapshot.WallCells
                    .Select(cell => (int)enemyPoint.ManhattanDistanceTo(new MapPoint(cell)))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                var projectedWallDistance = wallIds
                    .Select(cellId => (int)enemyPoint.ManhattanDistanceTo(
                        new MapPoint(ctx.Fighter.Fight.Map.Cells[cellId])))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                if (IsProgressiveWallImprovement(
                        bombsMoved,
                        wallIds.Count,
                        currentWallDistance,
                        projectedWallDistance))
                {
                    var wallProgress = currentWallDistance - projectedWallDistance;
                    var nearestWallCell = wallIds
                        .Select(cellId => ctx.Fighter.Fight.Map.Cells[cellId])
                        .Where(cell => cell != null)
                        .OrderBy(cell => enemyPoint.ManhattanDistanceTo(new MapPoint(cell)))
                        .ThenBy(cell => cell.Id)
                        .FirstOrDefault();
                    if (nearestWallCell != null)
                    {
                        ConsiderWallControlPlan(
                            ref bestPlan,
                            ref bestScore,
                            new RoublardWallControlPlan
                            {
                                Target = enemy,
                                Destination = nearestWallCell,
                                MovesEnemy = false,
                                MovesBombs = true,
                                ProjectedDangerAfter = snapshot.ScoreCellDanger(enemy.Cell) + 60 + wallProgress * 100,
                                Reason = "wall_approaches_enemy"
                            },
                            RoublardTacticalEvaluator.ScoreWallControlPlan("wall_approaches_enemy", false)
                                + wallProgress);
                    }
                }

                var currentBombDistance = snapshot.Bombs
                    .Where(bomb => bomb?.Cell != null)
                    .Select(bomb => (int)enemyPoint.ManhattanDistanceTo(bomb.Position.Point))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                var projectedBombDistance = projected
                    .Where(entry => entry?.Cell != null)
                    .Select(entry => (int)enemyPoint.ManhattanDistanceTo(new MapPoint(entry.Cell)))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                if (!IsProgressiveNetworkImprovement(
                        bombsMoved,
                        currentBombDistance,
                        projectedBombDistance))
                {
                    continue;
                }

                var networkProgress = currentBombDistance - projectedBombDistance;
                var nearestBombCell = projected
                    .Where(entry => entry?.Cell != null)
                    .OrderBy(entry => enemyPoint.ManhattanDistanceTo(new MapPoint(entry.Cell)))
                    .ThenBy(entry => entry.Cell.Id)
                    .Select(entry => entry.Cell)
                    .FirstOrDefault();
                if (nearestBombCell == null)
                    continue;

                ConsiderWallControlPlan(
                    ref bestPlan,
                    ref bestScore,
                    new RoublardWallControlPlan
                    {
                        Target = enemy,
                        Destination = nearestBombCell,
                        MovesEnemy = false,
                        MovesBombs = true,
                        ProjectedDangerAfter = snapshot.ScoreCellDanger(enemy.Cell) + 60 + networkProgress * 100,
                        Reason = "network_approaches_enemy"
                    },
                    RoublardTacticalEvaluator.ScoreWallControlPlan("network_approaches_enemy", false)
                        + networkProgress);
            }

            return bestPlan;
        }

        private static void ConsiderWallControlPlan(
            ref RoublardWallControlPlan bestPlan,
            ref int bestScore,
            RoublardWallControlPlan plan,
            int score)
        {
            if (plan == null || score <= bestScore)
                return;

            bestScore = score;
            bestPlan = plan;
        }

        internal static bool IsProgressiveWallImprovement(
            bool bombsMoved,
            int projectedWallCells,
            int distanceBefore,
            int distanceAfter)
        {
            return bombsMoved
                && projectedWallCells > 0
                && distanceBefore < int.MaxValue
                && distanceAfter < distanceBefore;
        }

        internal static bool IsProgressiveNetworkImprovement(
            bool bombsMoved,
            int distanceBefore,
            int distanceAfter)
        {
            return bombsMoved
                && distanceBefore < int.MaxValue
                && distanceAfter < distanceBefore;
        }

        internal static bool CanProjectBombMovement(
            bool canBePushed,
            bool aligned,
            int distance,
            int maxDistance)
        {
            return canBePushed
                && aligned
                && distance > 0
                && distance <= maxDistance;
        }

        private static RoublardTacticalActorState[] BuildProtectedActors(
            AdventurerContext ctx,
            Cell projectedCasterCell)
        {
            if (ctx?.Fighter == null)
                return new RoublardTacticalActorState[0];

            var actors = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null
                    && actor.IsAlive()
                    && actor.Cell != null
                    && !(actor is SummonedBomb))
                .Select(actor => new RoublardTacticalActorState
                {
                    Id = actor.Id,
                    CellId = actor.Cell.Id,
                    LifePoints = actor.LifePoints
                })
                .ToList();
            actors.RemoveAll(actor => actor.Id == ctx.Fighter.Id);
            actors.Add(new RoublardTacticalActorState
            {
                Id = ctx.Fighter.Id,
                CellId = (projectedCasterCell ?? ctx.Fighter.Cell).Id,
                LifePoints = ctx.Fighter.LifePoints
            });
            return actors.ToArray();
        }

        private static RoublardTacticalBombState ToTacticalBomb(
            SummonedBomb bomb,
            Cell projectedCell = null)
        {
            return new RoublardTacticalBombState
            {
                Id = bomb.Id,
                FamilyId = bomb.MonsterBombTemplate?.Template?.Id ?? 0,
                BindingTemplateId = bomb.MonsterBombTemplate?.Id ?? 0,
                CellId = (projectedCell ?? bomb.Cell).Id,
                ComboBonusPercent = bomb.DamageBonusPercent,
                IsCarried = bomb.IsCarried()
            };
        }

        private sealed class ProjectedBomb
        {
            public SummonedBomb Bomb { get; set; }

            public Cell Cell { get; set; }
        }

        private static Cell ProjectBombCell(FightActor fighter, int spellId, Cell center, SummonedBomb bomb)
        {
            var source = bomb?.Position?.Point;
            var centerPoint = center == null ? null : new MapPoint(center);
            var map = fighter?.Fight?.Map;
            if (map?.Cells == null || source == null || centerPoint == null)
                return null;

            var distance = source.ManhattanDistanceTo(centerPoint);
            if (!CanProjectBombMovement(
                    bomb.CanBePushed(),
                    source.IsOnSameLine(centerPoint),
                    (int)distance,
                    spellId == Botte ? 3 : 5))
            {
                return bomb.Cell;
            }

            var steps = spellId == Botte
                ? 4 - (int)distance
                : Math.Min(
                    GetAimantationBombPullDistance(fighter),
                    Math.Max(0, (int)distance - 1));
            var direction = spellId == Botte
                ? centerPoint.OrientationTo(source, false)
                : source.OrientationTo(centerPoint, false);
            var current = source;
            for (var step = 0; step < steps; step++)
            {
                var next = current.GetNearestCellInDirection(direction);
                if (next == null || next.CellId < 0 || next.CellId >= map.Cells.Length)
                    break;

                var cell = map.Cells[next.CellId];
                var occupant = cell == null ? null : fighter.Fight.GetOneFighter(cell);
                if (cell == null
                    || !cell.Walkable
                    || cell.NonWalkableDuringFight
                    || occupant != null && occupant.Id != bomb.Id)
                {
                    break;
                }

                current = next;
            }

            return map.Cells[current.CellId];
        }

        private static int GetAimantationBombPullDistance(FightActor fighter)
        {
            return fighter?.GetSpell(Aimantation)?.CurrentSpellLevel?.Effects
                .Where(effect => effect.EffectId == EffectsEnum.Effect_PullForward)
                .Select(effect => Math.Max(effect.Min, effect.Max))
                .DefaultIfEmpty(5)
                .Max() ?? 5;
        }

        private static int GetMovementRadius(AdventurerContext ctx, int spellId)
        {
            var spell = ctx?.Fighter?.GetSpell(spellId);
            var effects = spell?.CurrentSpellLevel?.Effects;
            if (effects == null)
                return spellId == Botte ? 3 : 5;

            return effects
                .Where(effect => effect.EffectId == EffectsEnum.Effect_PushBack
                    || effect.EffectId == EffectsEnum.Effect_PushBack_1103
                    || effect.EffectId == EffectsEnum.Effect_PullForward)
                .Select(effect => (int)effect.ZoneSize)
                .DefaultIfEmpty(spellId == Botte ? 3 : 5)
                .Max();
        }
    }
}

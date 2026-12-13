using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class XelorTelefragAdvisor : IReplanSafeMechanicAdvisor, IWholeTurnMechanicAdvisor
    {
        private const int CompliceMonsterId = 5144;

        public PlayableBreedEnum Breed => PlayableBreedEnum.Xelor;

        public bool ShouldUseWholeTurnProposal(
            AdventurerCandidate proposal,
            AdventurerTurnPlan bestSimplePlan)
        {
            if (proposal == null)
                return false;
            if (proposal.SpellId != XelorTelefragTacticalRules.CompliceSpellId
                && proposal.SpellId != XelorTelefragTacticalRules.TeleportationSpellId)
            {
                return true;
            }

            var followUp = new XelorTelefragConsumerOption(
                proposal.PlannedFollowUpSpellId,
                proposal.PlannedFollowUpApCost,
                proposal.ExpectedPayoff,
                proposal.PlannedFollowUpConsumesTelefrag,
                proposal.PlannedFollowUpSpellId > 0,
                XelorTelefragTacticalRules.IsFollowUpLegal(new XelorTelefragConsumerOption(
                    proposal.PlannedFollowUpSpellId,
                    proposal.PlannedFollowUpApCost,
                    proposal.ExpectedPayoff,
                    proposal.PlannedFollowUpConsumesTelefrag,
                    proposal.PlannedFollowUpSpellId > 0,
                    true)));
            var decision = XelorTelefragTacticalRules.EvaluateSequence(
                new XelorTelefragSequenceSnapshot(
                    availableAp: proposal.ApCost + proposal.ReservedAp,
                    compliceApCost: proposal.SpellId == XelorTelefragTacticalRules.CompliceSpellId
                        ? proposal.ApCost
                        : 0,
                    teleportationApCost: proposal.PlannedSetupApCost,
                    telefragRewardAp: proposal.PlannedApReward,
                    consumerSpellId: proposal.PlannedFollowUpSpellId,
                    consumerApCost: proposal.PlannedFollowUpApCost,
                    sequenceValue: proposal.ExpectedPayoff,
                    bestSimpleTurnValue: EstimateSimplePlanTacticalValue(bestSimplePlan),
                    bestSimpleTurnIsLethal: bestSimplePlan?.Actions.Any(action =>
                        action != null
                        && action.IsDamage
                        && (action.Priority == AdventurerCandidatePriority.Kill
                            || action.TargetLifePoints > 0
                            && action.EstimatedDamage >= action.TargetLifePoints)) == true,
                    exactGeometry: proposal.MechanicPayoffEvaluated,
                    consumerIsLearned: followUp.IsLearned,
                    consumerIsLegal: followUp.IsLegal));
            return decision.UseSequence;
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight?.Map == null || actions == null)
                return false;

            var targets = ctx.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .OrderBy(enemy => ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                .ThenBy(enemy => enemy.Id)
                .ToArray();
            if (targets == null || targets.Length == 0)
                return false;

            var directChoice = actions.FindBestLegalDirectDamageOpportunity();

            if (TryConsumeTelefrag(ctx, actions, targets))
            {
                ctx.Refresh();
                return true;
            }

            foreach (var generator in XelorTelefragTacticalRules.GetGeneratorCatalog())
            {
                if (!actions.IsSpellKnown(generator.SpellId))
                    continue;
                if (!XelorTelefragTacticalRules.HasExactProjectedGeometry(generator.SpellId))
                    continue;

                foreach (var target in targets.Where(target => !IsTelefragged(target)))
                {
                    if (XelorTelefragTacticalRules.IsRollbackGenerator(generator.SpellId))
                    {
                        if (TryCreateRollbackTelefrag(
                                ctx,
                                actions,
                                target,
                                generator.SpellId))
                        {
                            ctx.Refresh();
                            return true;
                        }
                    }
                    else if (TryCreateSymmetricTelefrag(
                        ctx,
                        actions,
                        target,
                        generator.SpellId))
                    {
                        ctx.Refresh();
                        return true;
                    }
                }
            }

            if (actions.ProposedCandidates.Any(candidate =>
                    candidate != null
                    && candidate.SpellId == XelorTelefragTacticalRules.CompliceSpellId))
            {
                ctx.Trace.Info(
                    "Xelor",
                    "complice proposal already staged; skipping alternate cell");
                return true;
            }

            return TryDirectDamageFallback(ctx, actions, directChoice);
        }

        private static bool TryConsumeTelefrag(
            AdventurerContext ctx,
            AdventurerActions actions,
            IEnumerable<FightActor> targets)
        {
            foreach (var target in targets.Where(IsTelefragged))
            {
                var payoff = FindCurrentTelefragPayoff(ctx, actions, target);
                if (XelorTelefragTacticalRules.GetNextSequenceStep(
                        hasComplice: FindOwnedComplice(ctx) != null,
                        targetIsTelefragged: true,
                        hasConsumer: payoff != null)
                    != XelorTelefragSequenceStep.Consumer)
                {
                    continue;
                }

                AdventurerCastPlan plan;
                if (payoff.ConsumesTelefrag)
                {
                    var stateId = target.HasState(XelorTelefragTacticalRules.TelefragStateId)
                        ? XelorTelefragTacticalRules.TelefragStateId
                        : XelorTelefragTacticalRules.TelefragAlternateStateId;
                    plan = actions.FindCastPlanAfterState(
                        payoff.SpellId,
                        target,
                        stateId);
                }
                else
                {
                    plan = actions.FindCastPlan(payoff.SpellId, target);
                }

                if (plan == null)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    plan,
                    target,
                    payoff.ConsumesTelefrag
                        ? "advisor: xelor reason=consume_verified_telefrag"
                        : "advisor: xelor reason=boost_verified_telefrag",
                    isDamage: payoff.Value > 0d);
                candidate.AllowOffDominantElement = true;
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = payoff.Value;
                candidate.ExpectedPayoff = payoff.Value;
                candidate.PlannedFollowUpSpellId = payoff.SpellId;
                candidate.PlannedFollowUpApCost = payoff.ApCost;
                candidate.PlannedFollowUpConsumesTelefrag = payoff.ConsumesTelefrag;
                candidate.RequiresImmediateReplan = true;
                if (!actions.Execute(candidate))
                    continue;

                ctx.Trace.Info(
                    "Xelor",
                    $"telefrag_step=payoff spell#{payoff.SpellId} target={target.Id} consumes={payoff.ConsumesTelefrag}");
                return true;
            }

            return false;
        }

        private static XelorTelefragConsumerOption FindCurrentTelefragPayoff(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            var stateId = target.HasState(XelorTelefragTacticalRules.TelefragStateId)
                ? XelorTelefragTacticalRules.TelefragStateId
                : XelorTelefragTacticalRules.TelefragAlternateStateId;
            return XelorTelefragTacticalRules.SelectPayoff(
                actions.GetKnownSpellFacts()
                    .Where(entry => entry?.Semantic != null)
                    .Select(entry => new XelorTelefragConsumerOption(
                        entry.SpellId,
                        GetSpellApCost(ctx, actions, entry.SpellId),
                        EstimateConsumerTacticalValue(ctx, entry, target),
                        XelorTelefragTacticalRules.IsRootTelefragConsumer(entry.SpellId),
                        actions.IsSpellKnown(entry.SpellId),
                        XelorTelefragTacticalRules.IsRootTelefragConsumer(entry.SpellId)
                            ? actions.FindCastPlanAfterState(entry.SpellId, target, stateId) != null
                            : actions.FindCastPlan(entry.SpellId, target) != null)),
                ctx.Fighter.AP,
                GetDominantSpellIds(ctx));
        }

        private static bool TryCreateSymmetricTelefrag(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int setupSpell)
        {
            var setup = ctx.Fighter.GetSpell(setupSpell)?.CurrentSpellLevel;
            if (setup == null)
                return false;

            var mode = XelorTelefragTacticalRules.GetSymmetricMode(setupSpell);
            var usesAnchorPivot = XelorTelefragTacticalRules.UsesAnchorPivot(setupSpell);
            var ownedComplice = FindOwnedComplice(ctx);
            var sourceCells = FindSetupSourceCells(
                    ctx,
                    target,
                    setupSpell,
                    (int)setup.Range,
                    ownedComplice)
                .OrderBy(cell => cell.Id == ctx.Fighter.Cell.Id ? 0 : 1)
                .ThenBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .ToArray();

            foreach (var sourceCell in sourceCells)
            {
                Cell anchorCell;
                FightActor pivot;
                if (usesAnchorPivot)
                {
                    anchorCell = GetRequiredAnchorCell(
                        ctx,
                        mode,
                        new MapPoint(sourceCell),
                        target.Position.Point);
                    if (anchorCell == null)
                    {
                        continue;
                    }

                    pivot = XelorTelefragTacticalRules.FindPivotOnCell(
                        ctx,
                        anchorCell,
                        target);
                }
                else
                {
                    anchorCell = null;
                    pivot = null;
                }

                if (mode == XelorSymmetricTeleportMode.MoveTargetAroundCaster
                    && !actions.CanCastOnCellFromCell(
                        setupSpell,
                        sourceCell,
                        target.Cell))
                {
                    continue;
                }

                if (mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                    && pivot != null
                    && !actions.CanCastOnCellFromCell(
                        setupSpell,
                        sourceCell,
                        pivot.Cell))
                {
                    continue;
                }

                FightActor collisionTarget = target;
                if (usesAnchorPivot
                    && !VerifySymmetricEnemyTelefrag(
                        ctx,
                        mode,
                        sourceCell,
                        target,
                        anchorCell,
                        pivot,
                        out collisionTarget))
                {
                    continue;
                }

                XelorTelefragConsumerOption payoff;
                var sequenceValue = EstimateSequenceValue(
                    ctx,
                    actions,
                    collisionTarget ?? target,
                    setupSpell,
                    pivot == null && usesAnchorPivot,
                    sourceCell,
                    anchorCell,
                    out payoff);
                if (payoff == null)
                {
                    continue;
                }

                if (usesAnchorPivot && pivot == null)
                {
                    if (ownedComplice != null)
                        continue;

                    if (!actions.IsSpellKnown(XelorTelefragTacticalRules.CompliceSpellId))
                        continue;

                    AdventurerCastPlan complicePlan;
                    if (!TryCreateProjectedCastPlan(
                            ctx,
                            actions,
                            XelorTelefragTacticalRules.CompliceSpellId,
                            sourceCell,
                            anchorCell,
                            null,
                            out complicePlan))
                        continue;

                    var compliceCandidate = AdventurerMechanicExecution.ToCandidate(
                        actions,
                        complicePlan,
                        null,
                        "advisor: xelor reason=complice_symmetric_telefrag_setup");
                    XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                        compliceCandidate,
                        ctx.Fighter.Cell,
                        sourceCell,
                        collisionTarget ?? target,
                        sequenceValue,
                        setupSpell,
                        GetSpellApCost(ctx, actions, setupSpell),
                        payoff,
                        includesComplice: true);
                    if (!actions.Execute(compliceCandidate))
                        continue;

                    ctx.Trace.Info(
                        "Xelor",
                        $"telefrag_step=complice target={(collisionTarget ?? target).Id} cell={anchorCell.Id} setup=spell#{setupSpell}");
                    return true;
                }

                FightActor spellTarget;
                Cell castCell;
                if (mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget)
                {
                    spellTarget = pivot ?? ownedComplice;
                    castCell = anchorCell;
                    if (spellTarget == null || castCell == null)
                        continue;
                }
                else
                {
                    spellTarget = target;
                    castCell = target.Cell;
                }

                AdventurerCastPlan setupPlan;
                if (!TryCreateProjectedCastPlan(
                        ctx,
                        actions,
                        setupSpell,
                        sourceCell,
                        castCell,
                        spellTarget,
                        out setupPlan))
                {
                    continue;
                }

                var setupCandidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    setupPlan,
                    spellTarget,
                    "advisor: xelor reason=symmetric_telefrag_setup",
                    isDamage: mode == XelorSymmetricTeleportMode.MoveTargetAroundCaster);
                XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                    setupCandidate,
                    ctx.Fighter.Cell,
                    sourceCell,
                    collisionTarget ?? target,
                    sequenceValue,
                    setupSpell,
                    GetSpellApCost(ctx, actions, setupSpell),
                    payoff,
                    includesComplice: false);
                if (!actions.Execute(setupCandidate))
                {
                    continue;
                }

                ctx.Trace.Info(
                    "Xelor",
                    $"telefrag_combo setup=spell#{setupSpell} target={(collisionTarget ?? target).Id} pivot={(pivot?.Id.ToString() ?? "complice")}");
                return true;
            }

            return false;
        }

        private static bool TryCreateRollbackTelefrag(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int setupSpell)
        {
            if (!XelorTelefragTacticalRules.TryGetRollbackDestinationCell(
                    target,
                    out var rollbackCell))
            {
                return false;
            }

            var setup = ctx.Fighter.GetSpell(setupSpell)?.CurrentSpellLevel;
            if (setup == null)
                return false;

            var pivot = XelorTelefragTacticalRules.FindPivotOnCell(
                ctx,
                rollbackCell,
                target);
            if (!XelorTelefragTacticalRules.CreatesEnemyTelefrag(ctx, target, rollbackCell, pivot))
                return false;

            var sourceCells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (cell.Id == ctx.Fighter.Cell.Id || ctx.Fighter.Fight.IsCellFree(cell)))
                .Where(cell => actions.CanCastOnCellFromCell(setupSpell, cell, target.Cell))
                .OrderBy(cell => cell.Id == ctx.Fighter.Cell.Id ? 0 : 1)
                .ThenBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .ToArray();

            foreach (var sourceCell in sourceCells)
            {
                XelorTelefragConsumerOption payoff;
                var sequenceValue = EstimateSequenceValue(
                    ctx,
                    actions,
                    target,
                    setupSpell,
                    pivot == null,
                    sourceCell,
                    rollbackCell,
                    out payoff);
                if (payoff == null)
                    continue;

                if (pivot == null)
                {
                    if (FindOwnedComplice(ctx) != null)
                        continue;

                    if (!actions.IsSpellKnown(XelorTelefragTacticalRules.CompliceSpellId))
                        continue;

                    AdventurerCastPlan complicePlan;
                    if (!TryCreateProjectedCastPlan(
                            ctx,
                            actions,
                            XelorTelefragTacticalRules.CompliceSpellId,
                            sourceCell,
                            rollbackCell,
                            null,
                            out complicePlan))
                        continue;

                    var compliceCandidate = AdventurerMechanicExecution.ToCandidate(
                        actions,
                        complicePlan,
                        null,
                        "advisor: xelor reason=complice_rollback_telefrag_setup");
                    XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                        compliceCandidate,
                        ctx.Fighter.Cell,
                        sourceCell,
                        target,
                        sequenceValue,
                        setupSpell,
                        GetSpellApCost(ctx, actions, setupSpell),
                        payoff,
                        includesComplice: true);
                    if (!actions.Execute(compliceCandidate))
                        continue;

                    ctx.Trace.Info(
                        "Xelor",
                        $"telefrag_step=complice rollback target={target.Id} cell={rollbackCell.Id}");
                    return true;
                }

                AdventurerCastPlan setupPlan;
                if (!TryCreateProjectedCastPlan(
                        ctx,
                        actions,
                        setupSpell,
                        sourceCell,
                        target.Cell,
                        target,
                        out setupPlan))
                    continue;

                var setupCandidate = AdventurerMechanicExecution.ToCandidate(
                    actions,
                    setupPlan,
                    target,
                    "advisor: xelor reason=rollback_telefrag_setup",
                    isDamage: true);
                XelorTelefragTacticalRules.ConfigureProjectedSequenceCandidate(
                    setupCandidate,
                    ctx.Fighter.Cell,
                    sourceCell,
                    target,
                    sequenceValue,
                    setupSpell,
                    GetSpellApCost(ctx, actions, setupSpell),
                    payoff,
                    includesComplice: false);
                if (!actions.Execute(setupCandidate))
                    continue;

                ctx.Trace.Info(
                    "Xelor",
                    $"telefrag_combo rollback setup=spell#{setupSpell} target={target.Id}");
                return true;
            }

            return false;
        }

        private static bool VerifySymmetricEnemyTelefrag(
            AdventurerContext ctx,
            XelorSymmetricTeleportMode mode,
            Cell sourceCell,
            FightActor movedTarget,
            Cell anchorCell,
            FightActor pivot,
            out FightActor collisionTarget)
        {
            collisionTarget = movedTarget;
            if (ctx?.Fighter?.Fight == null || sourceCell == null || movedTarget?.Cell == null)
                return false;

            var actorPositions = ctx.Fighter.Fight.GetAllFighters()
                .Where(actor => actor?.Cell != null)
                .Select(actor => new XelorActorPosition(
                    actor.Id,
                    actor.Position.Point.X,
                    actor.Position.Point.Y))
                .ToList();

            // When the sequence starts with Complice, the collision pivot does
            // not exist on the live board yet. Model it explicitly at the
            // symmetric anchor so Frappe/Teleportation geometry is evaluated
            // against the board state that will exist after the first step.
            const int projectedCompliceId = int.MinValue + 87;
            var projectedComplice = pivot == null && anchorCell != null;
            if (projectedComplice)
            {
                var anchorPoint = new MapPoint(anchorCell);
                actorPositions.Add(new XelorActorPosition(
                    projectedCompliceId,
                    anchorPoint.X,
                    anchorPoint.Y));
            }

            XelorActorPosition spellCaster;
            XelorActorPosition spellTarget;
            FightActor collidedActor;
            if (mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget)
            {
                if (pivot == null && anchorCell != null)
                {
                    if (!ctx.Fighter.Fight.IsCellFree(anchorCell))
                        return false;
                }
                else if (pivot == null)
                {
                    return false;
                }

                spellCaster = new XelorActorPosition(
                    ctx.Fighter.Id,
                    new MapPoint(sourceCell).X,
                    new MapPoint(sourceCell).Y);
                var anchorActor = pivot ?? movedTarget;
                spellTarget = new XelorActorPosition(
                    anchorActor.Id,
                    anchorActor.Position.Point.X,
                    anchorActor.Position.Point.Y);
            }
            else
            {
                spellCaster = new XelorActorPosition(
                    ctx.Fighter.Id,
                    new MapPoint(sourceCell).X,
                    new MapPoint(sourceCell).Y);
                spellTarget = new XelorActorPosition(
                    movedTarget.Id,
                    movedTarget.Position.Point.X,
                    movedTarget.Position.Point.Y);
            }

            var resolution = XelorTelefragTacticalRules.ResolveSymmetricMove(
                mode,
                spellCaster,
                spellTarget,
                actorPositions);
            if (!resolution.CreatesTelefrag)
                return false;

            var collidedProjectedComplice = projectedComplice
                && resolution.CollidedActorId == projectedCompliceId;
            collidedActor = collidedProjectedComplice
                ? null
                : ctx.Fighter.Fight.GetAllFighters()
                    .FirstOrDefault(actor => actor != null
                        && resolution.CollidedActorId.HasValue
                        && actor.Id == resolution.CollidedActorId.Value);
            if (!collidedProjectedComplice && collidedActor == null)
                return false;

            var movedActorId = resolution.MovedActorId;
            var involvesEnemy = ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && (enemy.Id == movedActorId
                    || collidedActor != null && enemy.Id == collidedActor.Id));
            if (!involvesEnemy)
                return false;

            if (mode == XelorSymmetricTeleportMode.MoveTargetAroundCaster)
            {
                if (pivot != null && collidedActor.Id != pivot.Id)
                    return false;
            }

            collisionTarget = ctx.Enemies.FirstOrDefault(enemy => enemy != null
                && enemy.IsAlive()
                && (enemy.Id == movedActorId
                    || collidedActor != null && enemy.Id == collidedActor.Id))
                ?? movedTarget;
            return true;
        }

        private static bool TryCreateProjectedCastPlan(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId,
            Cell sourceCell,
            Cell castCell,
            FightActor target,
            out AdventurerCastPlan plan)
        {
            plan = null;
            if (ctx?.Fighter?.Fight == null
                || ctx.Fighter.Cell == null
                || sourceCell == null
                || castCell == null
                || actions == null
                || !actions.CanCastOnCellFromCell(spellId, sourceCell, castCell))
            {
                return false;
            }

            var canPlanMovement = ctx.TurnCoordinator == null
                || ctx.TurnCoordinator.CanPlanMovement;
            if (!XelorTelefragTacticalRules.CanUseProjectedSource(
                    ctx.Fighter.Cell,
                    sourceCell,
                    canPlanMovement))
            {
                return false;
            }

            var movementCost = 0;
            if (sourceCell.Id != ctx.Fighter.Cell.Id)
            {
                var path = new Pathfinder(
                        new AdventurerFightCellsInformationProvider(ctx.Fighter.Fight, ctx.Fighter))
                    .FindPath(ctx.Fighter.Cell.Id, sourceCell.Id, false, ctx.Fighter.MP);
                if (path == null
                    || path.IsEmpty()
                    || path.EndCell?.Id != sourceCell.Id
                    || path.MPCost > ctx.Fighter.MP)
                {
                    return false;
                }

                movementCost = path.MPCost;
            }

            plan = new AdventurerCastPlan
            {
                SpellId = spellId,
                Target = target,
                CastCell = castCell,
                MoveCell = XelorTelefragTacticalRules.NormalizeMoveCell(
                    ctx.Fighter.Cell,
                    sourceCell),
                MovementCost = movementCost
            };
            return true;
        }

        private static IEnumerable<Cell> FindSetupSourceCells(
            AdventurerContext ctx,
            FightActor target,
            int setupSpell,
            int setupRange,
            SummonedMonster ownedComplice)
        {
            var map = ctx.Fighter.Fight.Map;
            var targetPoint = target.Position.Point;
            var mode = XelorTelefragTacticalRules.GetSymmetricMode(setupSpell);
            var compliceRange = ctx.Fighter.GetSpell(XelorTelefragTacticalRules.CompliceSpellId)?.CurrentSpellLevel != null
                ? (int)ctx.Fighter.GetSpell(XelorTelefragTacticalRules.CompliceSpellId).CurrentSpellLevel.Range
                : 0;
            return map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (cell.Id == ctx.Fighter.Cell.Id || ctx.Fighter.Fight.IsCellFree(cell)))
                .Where(cell =>
                {
                    var source = new MapPoint(cell);
                    var anchor = GetRequiredAnchorCell(
                        ctx,
                        mode,
                        source,
                        targetPoint);
                    if (anchor == null)
                        return false;

                    var pivot = XelorTelefragTacticalRules.FindPivotOnCell(ctx, anchor, target);
                    var castPoint = mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                        ? new MapPoint(anchor)
                        : targetPoint;
                    var distance = source.ManhattanDistanceTo(castPoint);
                    if (distance < 1 || distance > setupRange)
                        return false;

                    return pivot != null
                        || ctx.Fighter.Fight.IsCellFree(anchor)
                            && source.ManhattanDistanceTo(new MapPoint(anchor)) <= compliceRange;
                });
        }

        private static Cell GetRequiredAnchorCell(
            AdventurerContext ctx,
            XelorSymmetricTeleportMode mode,
            MapPoint source,
            MapPoint target,
            short? allowedOccupiedCellId = null)
        {
            int anchorX;
            int anchorY;
            if (!XelorTelefragTacticalRules.TryGetRequiredAnchor(
                    mode,
                    source.X,
                    source.Y,
                    target.X,
                    target.Y,
                    out anchorX,
                    out anchorY))
                return null;

            var anchor = new MapPoint(anchorX, anchorY);
            if (!anchor.IsInMap())
                return null;

            var cell = ctx.Fighter.Fight.Map.GetCell(anchor.CellId);
            if (cell == null || !cell.Walkable || cell.NonWalkableDuringFight)
                return null;

            if (ctx.Fighter.Fight.IsCellFree(cell))
                return cell;

            if (allowedOccupiedCellId.HasValue && cell.Id == allowedOccupiedCellId.Value)
                return cell;

            var pivot = XelorTelefragTacticalRules.FindPivotOnCell(ctx, cell, null);
            return pivot != null ? cell : null;
        }

        private static double EstimateSequenceValue(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int setupSpell,
            bool needsComplice,
            Cell sourceCell,
            Cell anchorCell,
            out XelorTelefragConsumerOption payoff)
        {
            var facts = actions.GetKnownSpellFacts()
                .FirstOrDefault(entry => entry != null && entry.SpellId == setupSpell);
            var setupDamage = facts?.Semantic != null
                ? AdventurerDamageEstimator.Estimate(facts.Semantic, ctx.Fighter, target)
                : 0;
            var setupCost = GetSpellApCost(ctx, actions, setupSpell);
            var compliceCost = needsComplice
                ? GetSpellApCost(ctx, actions, XelorTelefragTacticalRules.CompliceSpellId)
                : 0;
            var remainingApAfterTelefrag = Math.Max(
                0,
                ctx.Fighter.AP - setupCost - compliceCost + XelorTelefragTacticalRules.TelefragRewardAp);
            var mode = XelorTelefragTacticalRules.GetSymmetricMode(setupSpell);
            var projectedCasterCell = mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                ? target.Cell
                : sourceCell;
            var projectedTargetCell = mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                ? sourceCell
                : anchorCell ?? target.Cell;
            // A projected Complice/setup chain must reserve an element-matched
            // Telefrag payoff. Root consumers remain preferred, while Air uses
            // Fletrissement as its live Telefrag-state damage booster.
            payoff = XelorTelefragTacticalRules.SelectPayoff(
                actions.GetKnownSpellFacts()
                    .Where(entry => entry?.Semantic != null)
                    .Select(entry => new XelorTelefragConsumerOption(
                        entry.SpellId,
                        GetSpellApCost(ctx, actions, entry.SpellId),
                        EstimateConsumerTacticalValue(ctx, entry, target),
                        XelorTelefragTacticalRules.IsRootTelefragConsumer(entry.SpellId),
                        actions.IsSpellKnown(entry.SpellId),
                        XelorTelefragTacticalRules.IsRootTelefragConsumer(entry.SpellId)
                            ? target?.Cell != null
                                && actions.CanCastByHistory(entry.SpellId, target.Cell)
                                && (CanCastProjectedActorOnFutureCell(
                                        ctx,
                                        actions,
                                        entry.SpellId,
                                        projectedCasterCell,
                                        projectedTargetCell,
                                        XelorTelefragTacticalRules.TelefragStateId)
                                    || CanCastProjectedActorOnFutureCell(
                                        ctx,
                                        actions,
                                        entry.SpellId,
                                        projectedCasterCell,
                                        projectedTargetCell,
                                        XelorTelefragTacticalRules.TelefragAlternateStateId))
                            : actions.CanCastOnCellFromCell(
                                entry.SpellId,
                                projectedCasterCell,
                                projectedTargetCell))),
                remainingApAfterTelefrag,
                GetDominantSpellIds(ctx));

            var cycleValue = XelorTelefragTacticalRules.CalculateSequenceValue(
                setupDamage,
                payoff?.Value ?? 0d);
            return XelorTelefragTacticalRules.EstimateChainedTurnValue(
                ctx.Fighter.AP,
                compliceCost,
                setupCost,
                payoff?.ApCost ?? 0,
                cycleValue);
        }

        private static bool CanCastProjectedActorOnFutureCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId,
            Cell sourceCell,
            Cell futureTargetCell,
            int stateId)
        {
            if (actions == null
                || futureTargetCell == null
                || !actions.CanCastByHistory(spellId, futureTargetCell))
            {
                return false;
            }

            if (actions.CanCastOnCellFromCellAfterState(spellId, sourceCell, futureTargetCell, stateId))
                return true;

            var fighter = ctx?.Fighter;
            var spell = fighter?.GetSpell(spellId);
            var level = spell?.CurrentSpellLevel;
            if (fighter?.Fight == null || sourceCell == null || futureTargetCell == null || level == null)
                return false;
            if (level.StatesForbidden != null && level.StatesForbidden.Contains(stateId))
                return false;

            var source = new MapPoint(sourceCell);
            var target = new MapPoint(futureTargetCell);
            var distance = source.ManhattanDistanceTo(target);
            var range = fighter.GetSpellRange(level);
            if (distance < level.MinRange || distance > range)
                return false;
            if (!fighter.IsInCastZone(level, source, futureTargetCell, spell))
                return false;
            if (level.CastTestLos && !fighter.Fight.CanBeSeen(futureTargetCell, sourceCell))
                return false;

            // The projected target actor is not on futureTargetCell yet. The
            // normal runtime legality check therefore rejects NeedTakenCell
            // spells even though the completed telefrag sequence will move the
            // actor there before the payoff cast.
            return true;
        }

        private static double EstimateConsumerTacticalValue(
            AdventurerContext ctx,
            AdventurerSpellFacts facts,
            FightActor target)
        {
            if (ctx?.Fighter == null || facts?.Semantic == null || target == null)
                return 0d;

            var damage = AdventurerDamageEstimator.Estimate(
                facts.Semantic,
                ctx.Fighter,
                target);
            var contract = new AdventurerSpellInventoryBuilder().BuildCurrentLevelContract(
                facts.Spell,
                PlayableBreedEnum.Xelor);
            var control = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                contract,
                new[] { XelorTelefragTacticalRules.TelefragAlternateStateId },
                target);
            return AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                damage,
                control);
        }

        private static ISet<int> GetDominantSpellIds(AdventurerContext ctx)
        {
            return new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
        }

        private static double EstimateSimplePlanTacticalValue(AdventurerTurnPlan plan)
        {
            if (plan == null)
                return 0d;

            var contractBuilder = new AdventurerSpellInventoryBuilder();
            return plan.Actions.Sum(action =>
            {
                if (action == null)
                    return 0d;

                var contract = contractBuilder.BuildCurrentLevelContract(
                    action.Spell,
                    PlayableBreedEnum.Xelor);
                var control = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                    contract,
                    new int[0],
                    action.Target);
                return AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                    action.EstimatedDamage,
                    control);
            });
        }

        private static int GetSpellApCost(
            AdventurerContext ctx,
            AdventurerActions actions,
            int spellId)
        {
            var level = ctx.Fighter.GetSpell(spellId)?.CurrentSpellLevel;
            if (level != null)
                return (int)level.ApCost;

            return actions.GetKnownSpellFacts()
                .FirstOrDefault(entry => entry != null && entry.SpellId == spellId)
                ?.Semantic?.ApCost ?? 0;
        }

        private static bool TryDirectDamageFallback(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerActions.FallbackDamageChoice directChoice)
        {
            if (directChoice == null
                || !actions.TryCastFirstLegalDamage(
                    "advisor: xelor reason=no_legal_dominant_telefrag_cycle"))
            {
                return false;
            }

            ctx.Refresh();
            return true;
        }

        internal static bool ShouldReserveCompliceForExactSetup(AdventurerElement element)
        {
            return element == AdventurerElement.Fire
                || element == AdventurerElement.Earth;
        }

        private static bool IsTelefragged(FightActor actor)
        {
            return actor != null
                && (actor.NeedTelefragState
                    || actor.HasState(XelorTelefragTacticalRules.TelefragStateId)
                    || actor.HasState(XelorTelefragTacticalRules.TelefragAlternateStateId));
        }

        private static SummonedMonster FindOwnedComplice(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons?
                .OfType<SummonedMonster>()
                .FirstOrDefault(summon => summon != null
                    && summon.IsAlive()
                    && summon.Monster != null
                    && summon.Monster.MonsterId == CompliceMonsterId);
        }
    }
}

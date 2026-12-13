using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public sealed class AdventurerAlliedPortalCandidateSource
    {
        public IEnumerable<AdventurerCandidate> Generate(
            AdventurerContext context,
            AdventurerActions actions,
            Func<bool> planningExpired = null)
        {
            if (IsPlanningExpired(planningExpired)
                || context?.Breed == Stump.DofusProtocol.Enums.PlayableBreedEnum.Eliotrope
                || context?.Fighter?.Fight?.PortalsManager == null
                || actions == null)
                yield break;

            var portals = GetActiveTeamPortals(context).ToList();
            if (portals.Count < 2)
                yield break;

            var portalCells = portals.Select(portal => portal.CenterCell).ToList();
            var signature = BuildCurrentSignature(portals);
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    && facts.Semantic.ApCost <= context.Fighter.AP))
            {
                if (IsPlanningExpired(planningExpired))
                    yield break;

                foreach (var target in AdventurerActions.GetPreferredEnemyTargets(context)
                    .Where(target => target?.Cell != null && target.IsAlive()))
                {
                    if (IsPlanningExpired(planningExpired))
                        yield break;

                    foreach (var entry in portalCells)
                    {
                        if (IsPlanningExpired(planningExpired))
                            yield break;

                        var plan = actions.FindCastPlanOnCell(facts.SpellId, entry);
                        if (plan == null || plan.MoveCell != null && portalCells.Any(cell => cell.Id == plan.MoveCell.Id))
                            continue;

                        var casterCell = plan.MoveCell ?? context.Fighter.Cell;
                        var projection = context.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                            context.Fighter,
                            casterCell,
                            entry,
                            entry,
                            portalCells);
                        if (projection.IsBlockedExit || !projection.IsCastedInPortal
                            || projection.TargetedCell == null || projection.CastCell == null)
                            continue;
                        if (!actions.WouldDamageHitTarget(
                            facts.SpellId,
                            target,
                            projection.TargetedCell,
                            projection.CastCell))
                            continue;
                        if (actions.WouldHitAlly(facts.SpellId, projection.TargetedCell, projection.CastCell))
                            continue;

                        var multiplier = EliotropePortalRules.ComputeDamageMultiplier((int)projection.CastDistance);
                        var estimatedDamage = (int)Math.Round(
                            AdventurerDamageEstimator.Estimate(facts.Semantic, context.Fighter, target) * multiplier);
                        var route = new AdventurerAlliedPortalRoute(
                            signature,
                            entry.Id,
                            projection.CastCell.Id,
                            projection.TargetedCell.Id,
                            target.Id,
                            target.Cell.Id,
                            target.IsAlive());
                        var candidate = CreateRoutedCandidate(
                            facts,
                            target,
                            entry,
                            plan.MoveCell,
                            plan.MovementCost,
                            estimatedDamage,
                            route);
                        if (!actions.CanCastByHistory(candidate.SpellId, candidate.CastCell))
                            continue;

                        string executionRejection;
                        if (!actions.CanExecutePlannedCandidate(candidate, out executionRejection))
                            continue;

                        AdventurerContractOutcomeEvaluator.Instance.Evaluate(
                            candidate,
                            context.Breed,
                            context.Fighter,
                            target,
                            projection.TargetedCell);
                        if (candidate.ContractOutcome != null && !candidate.ContractOutcome.HasMeaningfulOutcome)
                            continue;

                        if (IsPlanningExpired(planningExpired))
                            yield break;

                        context.Trace?.Info(
                            "TeamSynergy",
                            "ally portal candidate spell#" + candidate.SpellId
                            + " actor=" + context.Fighter.Id
                            + " target=" + target.Id
                            + " entry=" + entry.Id
                            + " exit=" + route.ExitCellId
                            + " projected=" + route.ProjectedTargetCellId
                            + " estimated=" + estimatedDamage);
                        yield return candidate;
                    }
                }
            }
        }

        public static AdventurerCandidate CreateRoutedCandidate(
            AdventurerSpellFacts facts,
            FightActor target,
            Cell entryCell,
            Cell moveCell,
            int movementCost,
            int estimatedDamage,
            AdventurerAlliedPortalRoute route)
        {
            if (facts == null)
                throw new ArgumentNullException(nameof(facts));

            return new AdventurerCandidate
            {
                Spell = facts.Spell,
                SpellId = facts.SpellId,
                Semantic = facts.Semantic,
                Target = target,
                TargetId = target != null ? target.Id : 0d,
                CastCell = entryCell,
                MoveCell = moveCell,
                MovementCost = movementCost,
                ApCost = facts.Semantic?.ApCost ?? 0,
                IsDamage = true,
                IsPortalRouted = true,
                PortalRoute = route,
                EstimatedDamage = estimatedDamage,
                TargetLifePoints = target?.LifePoints ?? 0,
                TargetMaxLifePoints = target?.MaxLifePoints ?? 0,
                TargetAP = target?.AP ?? 0,
                TargetMP = target?.MP ?? 0,
                IntentSource = "AlliedPortalAttack",
                IntentPurpose = "ally portal attack",
                Reason = "team: attack through ally portal"
            };
        }

        public static bool IsRouteCurrent(
            AdventurerContext context,
            AdventurerCandidate candidate,
            Cell casterCell)
        {
            if (candidate?.PortalRoute == null || context?.Fighter?.Fight?.PortalsManager == null)
                return false;

            var route = candidate.PortalRoute;
            if (candidate.Target == null || candidate.Target.Id != route.TargetActorId)
                return false;

            var target = context.Fighter.Fight.GetOneFighter(route.TargetActorId);
            if (target?.Cell == null
                || !route.MatchesTarget(target.Id, target.Cell.Id, target.IsAlive()))
                return false;

            var portals = GetActiveTeamPortals(context).ToList();
            var signature = BuildCurrentSignature(portals);
            if (!route.MatchesNetwork(signature))
                return false;

            var entry = portals.Select(portal => portal.CenterCell)
                .FirstOrDefault(cell => cell.Id == route.EntryCellId);
            if (entry == null)
                return false;

            var projection = context.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                context.Fighter,
                casterCell ?? context.Fighter.Cell,
                entry,
                entry,
                portals.Select(portal => portal.CenterCell));
            return projection.IsCastedInPortal
                && !projection.IsBlockedExit
                && projection.CastCell?.Id == route.ExitCellId
                && projection.TargetedCell?.Id == route.ProjectedTargetCellId;
        }

        private static IEnumerable<Portal> GetActiveTeamPortals(AdventurerContext context)
        {
            return context.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster != null
                    && portal.Caster.Team == context.Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null
                    && context.Fighter.Fight.GetOneFighter(portal.CenterCell) == null)
                .OrderBy(portal => portal.Id);
        }

        private static string BuildCurrentSignature(IEnumerable<Portal> portals)
        {
            return AdventurerAlliedPortalRoute.BuildNetworkSignature(
                portals.Select(portal => new AdventurerPortalSnapshot(portal.Id, portal.CenterCell.Id)));
        }

        private static bool IsPlanningExpired(Func<bool> planningExpired)
        {
            return planningExpired != null && planningExpired();
        }
    }
}

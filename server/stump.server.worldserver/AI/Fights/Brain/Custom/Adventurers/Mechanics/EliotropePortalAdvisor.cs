using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EliotropePortalAdvisor : IBreedMechanicAdvisor, IBreedMechanicMovementAdvisor, IBreedMechanicPathAdvisor
    {
        private readonly EliotropePortalController m_controller = new EliotropePortalController();

        public PlayableBreedEnum Breed => PlayableBreedEnum.Eliotrope;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            return m_controller.TryAct(ctx, actions);
        }

        public BreedMechanicMovementEvaluation EvaluateMovementCell(
            AdventurerContext ctx,
            Cell cell,
            FightActor target,
            bool postActionFlee)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return BreedMechanicMovementEvaluation.Reject("portal movement input missing");

            var alliedActivePortalCells = ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster?.Team == ctx.Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null)
                .Select(portal => portal.CenterCell.Id)
                .ToArray();
            if (EliotropePortalRules.IsAlliedActivePortalCell(alliedActivePortalCells, cell.Id))
            {
                return BreedMechanicMovementEvaluation.Reject("portal network keeps the active portal cell reserved");
            }

            if (alliedActivePortalCells.Length >= 2
                && target?.Cell != null
                && ctx.Fighter.Cell != null)
            {
                var currentTargetDistance = (int)new MapPoint(ctx.Fighter.Cell)
                    .ManhattanDistanceTo(target.Position.Point);
                var destinationTargetDistance = (int)new MapPoint(cell)
                    .ManhattanDistanceTo(target.Position.Point);
                var damageSucceeded = ctx.Trace?.HasMarker(AdventurerDecisionMarker.DamageSucceeded) == true;
                if (!EliotropePortalRules.ShouldAllowSharedMovement(
                    alliedActivePortalCells.Length,
                    damageSucceeded,
                    7,
                    currentTargetDistance,
                    destinationTargetDistance))
                {
                    return BreedMechanicMovementEvaluation.Reject(
                        "portal network blocks approach before a routed attack");
                }
            }

            return alliedActivePortalCells.Length == 0
                ? BreedMechanicMovementEvaluation.Accept(0d, null)
                : BreedMechanicMovementEvaluation.Accept(20d, "portal network preserves non-portal route cells");
        }

        public IEnumerable<short> GetForbiddenPathCells(IFight fight, CompanionActor fighter)
        {
            if (fight == null || fighter?.Team == null)
                return Enumerable.Empty<short>();

            return fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal?.Caster?.Team != null
                    && portal.CenterCell != null
                    && IsTeamPortalHazard(
                        (int)fighter.Team.Id,
                        (int)portal.Caster.Team.Id,
                        portal.IsActive))
                .Select(portal => portal.CenterCell.Id)
                .ToArray();
        }

        internal static bool IsTeamPortalHazard(int fighterTeamId, int portalTeamId, bool active)
        {
            return active && fighterTeamId == portalTeamId;
        }
    }
}

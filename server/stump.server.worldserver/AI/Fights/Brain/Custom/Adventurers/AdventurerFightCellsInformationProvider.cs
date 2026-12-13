using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Adventurer pathfinding view. In addition to regular fight blockers, it
    /// treats the Adventurer's own dangerous mechanic cells as obstacles so a
    /// route can go around them instead of being rejected only at execution.
    /// </summary>
    public sealed class AdventurerFightCellsInformationProvider : AIFightCellsInformationProvider
    {
        private readonly HashSet<short> m_forbiddenCells;

        public AdventurerFightCellsInformationProvider(
            IFight fight,
            FightActor fighter,
            bool allowOwnedTrapBuffer = false,
            bool allowTeamPortalTraversal = false)
            : base(fight, fighter)
        {
            m_forbiddenCells = BuildForbiddenCells(
                fight,
                fighter,
                allowOwnedTrapBuffer,
                allowTeamPortalTraversal);
        }

        public override bool IsCellWalkable(short cell)
        {
            if (Fighter?.Cell != null
                && Fighter.Cell.Id != cell
                && m_forbiddenCells.Contains(cell))
            {
                return false;
            }

            return base.IsCellWalkable(cell);
        }

        private static HashSet<short> BuildForbiddenCells(
            IFight fight,
            FightActor fighter,
            bool allowOwnedTrapBuffer,
            bool allowTeamPortalTraversal)
        {
            var companion = fighter as CompanionActor;
            if (fight?.Map?.Cells == null
                || fighter == null
                || companion == null)
            {
                return new HashSet<short>();
            }

            HashSet<short> forbiddenCells;
            if (allowOwnedTrapBuffer && companion.Breed == PlayableBreedEnum.Sram)
            {
                forbiddenCells = new HashSet<short>(fight.GetTriggers()
                    .OfType<Trap>()
                    .Where(trap => trap.Caster == fighter && trap.CenterCell != null)
                    .Select(trap => trap.CenterCell.Id));
            }
            else
            {
                var advisor = AdventurerMechanicRegistry.Instance.Resolve(companion.Breed)
                    as IBreedMechanicPathAdvisor;
                forbiddenCells = advisor == null
                    ? new HashSet<short>()
                    : new HashSet<short>(advisor.GetForbiddenPathCells(fight, companion)
                        ?? Enumerable.Empty<short>());
            }

            var activeTeamPortalCellIds = fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal?.CenterCell != null
                    && portal.IsActive
                    && portal.Caster?.Team == fighter.Team)
                .Select(portal => portal.CenterCell.Id);
            return ApplyTeamPortalTraversalPolicy(
                forbiddenCells,
                activeTeamPortalCellIds,
                allowTeamPortalTraversal);
        }

        public static HashSet<short> ApplyTeamPortalTraversalPolicy(
            IEnumerable<short> mechanicForbiddenCellIds,
            IEnumerable<short> activeTeamPortalCellIds,
            bool allowTeamPortalTraversal)
        {
            var forbiddenCells = new HashSet<short>(
                mechanicForbiddenCellIds ?? Enumerable.Empty<short>());
            var portalCellIds = activeTeamPortalCellIds ?? Enumerable.Empty<short>();
            if (allowTeamPortalTraversal)
                forbiddenCells.ExceptWith(portalCellIds);
            else
                forbiddenCells.UnionWith(portalCellIds);

            return forbiddenCells;
        }

        internal static int DistanceOutsideRange(int distance, int minRange, int maxRange)
        {
            if (distance < minRange)
                return minRange - distance;
            return distance > maxRange ? distance - maxRange : 0;
        }
    }

    /// <summary>
    /// Executes the exact same safe routing rules used by Adventurer planning.
    /// The generic AI move action cannot know about breed mechanic hazards.
    /// </summary>
    internal sealed class AdventurerMoveAction : MoveAction
    {
        public AdventurerMoveAction(FightActor fighter, Cell destinationCell)
            : base(fighter, destinationCell)
        {
        }

        public bool AllowOwnedTrapBuffer { get; set; }
        public bool AllowTeamPortalTraversal { get; set; }

        protected override RunStatus Run(object context)
        {
            if (!Fighter.CanMove())
                return RunStatus.Failure;

            if (DestinationId == Fighter.Cell.Id)
                return RunStatus.Success;

            var pathfinder = new Pathfinder(
                new AdventurerFightCellsInformationProvider(
                    Fighter.Fight,
                    Fighter,
                    AllowOwnedTrapBuffer,
                    AllowTeamPortalTraversal));
            var path = pathfinder.FindPath(Fighter.Position.Cell.Id, DestinationId, false, Fighter.MP);

            if (path == null || path.IsEmpty())
                return RunStatus.Failure;

            if (path.MPCost > Fighter.MP && !AttemptOnly)
                return RunStatus.Failure;

            var sourceCellId = Fighter.Cell.Id;
            var portalTraversalDestination = AllowTeamPortalTraversal
                && Fighter.Fight.GetTriggers()
                    .OfType<Portal>()
                    .Any(portal => portal?.CenterCell?.Id == DestinationId
                        && portal.IsActive
                        && portal.Caster?.Team == Fighter.Team);
            var success = Fighter.StartMove(path);
            // A portal is a stop-movement trigger.  Depending on the live
            // map shape, the server can stop one cell before the portal
            // center.  Keep that real progress instead of retrying the same
            // blocked route until the whole escape is reported as a failure.
            if (success
                && AllowTeamPortalTraversal
                && Fighter.Cell.Id != sourceCellId
                && Fighter.Cell.Id != DestinationId)
            {
                return RunStatus.Success;
            }
            var lastPosition = Fighter.Cell.Id;
            var tries = 0;
            while (success
                && Fighter.Cell.Id != DestinationId
                && Fighter.CanMove()
                && tries <= MaxMovesTries)
            {
                path = pathfinder.FindPath(Fighter.Position.Cell.Id, DestinationId, false, Fighter.MP);
                if (path == null || path.IsEmpty() || path.MPCost > Fighter.MP)
                    return RunStatus.Failure;

                success = Fighter.StartMove(path);
                if (Fighter.Cell.Id == lastPosition)
                    return RunStatus.Failure;

                lastPosition = Fighter.Cell.Id;
                tries++;
            }

            return success ? RunStatus.Success : RunStatus.Failure;
        }
    }

    /// <summary>
    /// Safe Adventurer replacement for the generic StayInRange fallback.
    /// It selects and executes the destination with the same mechanic-aware
    /// provider instead of switching back to the generic MoveAction.
    /// </summary>
    internal sealed class AdventurerStayInRangeAction : AIAction
    {
        private readonly int m_minRange;
        private readonly int m_maxRange;
        private readonly bool m_lineOfSight;

        public AdventurerStayInRangeAction(
            FightActor fighter,
            int minRange,
            int maxRange,
            bool lineOfSight)
            : base(fighter)
        {
            m_minRange = minRange;
            m_maxRange = maxRange;
            m_lineOfSight = lineOfSight;
        }

        protected override RunStatus Run(object context)
        {
            if (!Fighter.CanMove() || Fighter.Brain == null || Fighter.Fight?.Map?.Cells == null)
                return RunStatus.Failure;

            var enemies = Fighter.Brain.Environment.GetVisibleEnemies()
                .Where(enemy => enemy?.Cell != null && enemy.IsAlive())
                .ToArray();
            if (enemies.Length == 0)
                return RunStatus.Failure;

            var provider = new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter);
            var pathfinder = new Pathfinder(provider);
            var destination = Fighter.Fight.Map.Cells
                .Where(cell => cell != null && provider.IsCellWalkable(cell.Id))
                .Where(cell => !m_lineOfSight
                    || enemies.Any(enemy => Fighter.Fight.CanBeSeen(cell, enemy.Cell, false, Fighter)))
                .Select(cell => new
                {
                    Cell = cell,
                    Distance = (int)enemies.Min(enemy =>
                        new MapPoint(cell).ManhattanDistanceTo(enemy.Position.Point)),
                    Path = cell.Id == Fighter.Cell.Id
                        ? null
                        : pathfinder.FindPath(Fighter.Cell.Id, cell.Id, false, Fighter.MP)
                })
                .Where(entry => entry.Cell.Id == Fighter.Cell.Id
                    || entry.Path != null
                    && !entry.Path.IsEmpty()
                    && entry.Path.EndCell?.Id == entry.Cell.Id
                    && entry.Path.MPCost <= Fighter.MP)
                .OrderBy(entry => AdventurerFightCellsInformationProvider.DistanceOutsideRange(
                    entry.Distance,
                    m_minRange,
                    m_maxRange))
                .ThenBy(entry => entry.Path?.MPCost ?? 0)
                .ThenBy(entry => entry.Cell.Id)
                .FirstOrDefault();

            if (destination == null)
                return RunStatus.Failure;
            if (destination.Cell.Id == Fighter.Cell.Id)
                return RunStatus.Success;

            return new AdventurerMoveAction(Fighter, destination.Cell)
            {
                AttemptOnly = true
            }.YieldExecute(context);
        }

    }
}

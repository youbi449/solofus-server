using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Stump.Server.WorldServer.Game.Fights.Triggers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EliotropePortalSnapshot
    {
        public EliotropePortalSnapshot(
            int portalId,
            short cellId,
            double casterId,
            bool isOwned,
            bool isActive,
            bool isNeutral,
            bool isOccupied,
            bool isTeamPortal = true)
        {
            PortalId = portalId;
            CellId = cellId;
            CasterId = casterId;
            IsOwned = isOwned;
            IsActive = isActive;
            IsNeutral = isNeutral;
            IsOccupied = isOccupied;
            IsTeamPortal = isTeamPortal;
        }

        public int PortalId { get; private set; }
        public short CellId { get; private set; }
        public double CasterId { get; private set; }
        public bool IsOwned { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsNeutral { get; private set; }
        public bool IsOccupied { get; private set; }
        public bool IsTeamPortal { get; private set; }
        public bool IsAllied => IsTeamPortal && !IsOwned;
        public bool IsEnemy => !IsTeamPortal;
        public bool IsUsable => IsActive && !IsNeutral && !IsOccupied;
    }

    /// <summary>
    /// Server-authoritative portal inventory for one adventurer decision.
    /// It deliberately keeps inactive and neutral portals because the server
    /// still counts them against the four-portal team limit.
    /// </summary>
    public sealed class EliotropePortalNetworkState
    {
        private readonly IReadOnlyList<EliotropePortalSnapshot> m_teamPortals;
        private readonly IReadOnlyList<EliotropePortalSnapshot> m_enemyPortals;
        private readonly IReadOnlyList<EliotropePortalSnapshot> m_usablePortals;
        private readonly IReadOnlyList<EliotropePortalSnapshot> m_ownedUsablePortals;

        private EliotropePortalNetworkState(IReadOnlyList<EliotropePortalSnapshot> teamPortals)
        {
            var allPortals = teamPortals ?? new List<EliotropePortalSnapshot>();
            m_teamPortals = allPortals.Where(portal => portal.IsTeamPortal).ToList();
            m_enemyPortals = allPortals.Where(portal => portal.IsEnemy).ToList();
            m_usablePortals = m_teamPortals.Where(portal => portal.IsUsable).ToList();
            m_ownedUsablePortals = m_usablePortals.Where(portal => portal.IsOwned).ToList();
            Signature = string.Join(",", m_teamPortals.Select(portal => string.Format(
                "{0}:{1}:{2}:{3}:{4}",
                portal.PortalId,
                portal.CellId,
                portal.IsOwned ? 1 : 0,
                portal.IsActive ? 1 : 0,
                portal.IsNeutral ? 1 : 0)));
        }

        public IReadOnlyList<EliotropePortalSnapshot> TeamPortals => m_teamPortals;
        public IReadOnlyList<EliotropePortalSnapshot> EnemyPortals => m_enemyPortals;
        public IReadOnlyList<EliotropePortalSnapshot> UsablePortals => m_usablePortals;
        public IReadOnlyList<EliotropePortalSnapshot> OwnedUsablePortals => m_ownedUsablePortals;
        public int TotalTeamPortalCount => m_teamPortals.Count;
        public bool IsAtServerLimit => TotalTeamPortalCount >= 4;
        public EliotropePortalSnapshot ServerRemovalCandidate => m_teamPortals.FirstOrDefault();
        public bool ReplacementWouldRemoveAlliedPortal => IsAtServerLimit
            && ServerRemovalCandidate != null
            && !ServerRemovalCandidate.IsOwned;
        public bool CanReplaceServerRemovalCandidate => IsAtServerLimit
            && ServerRemovalCandidate != null
            && ServerRemovalCandidate.IsOwned;
        public string Signature { get; private set; }

        public bool CanRemoveTeamPortalAtCell(short cellId)
        {
            var portal = m_teamPortals.FirstOrDefault(entry => entry.CellId == cellId);
            return portal == null || portal.IsOwned;
        }

        public static EliotropePortalNetworkState FromSnapshots(IEnumerable<EliotropePortalSnapshot> snapshots)
        {
            return new EliotropePortalNetworkState((snapshots ?? Enumerable.Empty<EliotropePortalSnapshot>()).ToList());
        }

        public static EliotropePortalNetworkState Capture(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight == null)
                return FromSnapshots(null);

            var fighter = ctx.Fighter;
            var occupiedCellIds = new HashSet<short>(fighter.Fight
                .GetAllFighters(entry => entry.IsAlive() && entry.Cell != null)
                .Select(entry => entry.Cell.Id));
            var snapshots = fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal?.Caster != null)
                .Select(portal => new EliotropePortalSnapshot(
                    portal.Id,
                    portal.CenterCell != null ? portal.CenterCell.Id : (short)-1,
                    portal.Caster.Id,
                    portal.Caster == fighter,
                    portal.IsActive,
                    portal.IsNeutral,
                    portal.CenterCell == null || occupiedCellIds.Contains(portal.CenterCell.Id),
                    portal.Caster.Team == fighter.Team))
                .ToList();

            return FromSnapshots(snapshots);
        }
    }

    public sealed class EliotropeTargetCandidate
    {
        public EliotropeTargetCandidate(double targetId, double tacticalScore, bool guaranteedLethal = false, bool alive = true)
        {
            TargetId = targetId;
            TacticalScore = tacticalScore;
            GuaranteedLethal = guaranteedLethal;
            Alive = alive;
        }

        public double TargetId { get; private set; }
        public double TacticalScore { get; private set; }
        public bool GuaranteedLethal { get; private set; }
        public bool Alive { get; private set; }
    }

    public static class EliotropeTargetSelector
    {
        public const double SwitchThreshold = 1.25d;

        public static EliotropeTargetCandidate Select(
            IEnumerable<EliotropeTargetCandidate> candidates,
            double? currentTargetId)
        {
            var alive = (candidates ?? Enumerable.Empty<EliotropeTargetCandidate>())
                .Where(candidate => candidate != null && candidate.Alive)
                .ToList();
            if (alive.Count == 0)
                return null;

            var lethal = alive
                .Where(candidate => candidate.GuaranteedLethal)
                .OrderByDescending(candidate => candidate.TacticalScore)
                .ThenBy(candidate => candidate.TargetId)
                .FirstOrDefault();
            if (lethal != null)
                return lethal;

            var best = alive
                .OrderByDescending(candidate => candidate.TacticalScore)
                .ThenBy(candidate => candidate.TargetId)
                .First();
            if (!currentTargetId.HasValue)
                return best;

            var current = alive.FirstOrDefault(candidate => candidate.TargetId == currentTargetId.Value);
            if (current == null)
                return best;

            return best.TargetId != current.TargetId
                && best.TacticalScore > Math.Max(1d, current.TacticalScore) * SwitchThreshold
                    ? best
                    : current;
        }
    }

    public static class EliotropePortalRules
    {
        private static readonly EliotropePortalDecisionModule s_decisionModule =
            new EliotropePortalDecisionModule();

        public static bool IsAlliedActivePortalCell(
            IEnumerable<short> portalCellIds,
            short cellId)
        {
            return (portalCellIds ?? Enumerable.Empty<short>()).Contains(cellId);
        }

        public static bool PathUsesAlliedActivePortal(
            IEnumerable<short> pathCellIds,
            IEnumerable<short> portalCellIds)
        {
            var alliedPortalCells = new HashSet<short>(portalCellIds ?? Enumerable.Empty<short>());
            return (pathCellIds ?? Enumerable.Empty<short>())
                .Skip(1)
                .Any(alliedPortalCells.Contains);
        }

        public static EliotropePortalRetreatCandidate SelectSetupRetreat(
            int currentTargetDistance,
            IEnumerable<EliotropePortalRetreatCandidate> candidates)
        {
            return (candidates ?? Enumerable.Empty<EliotropePortalRetreatCandidate>())
                .Where(candidate => candidate != null
                    && candidate.TargetDistance > currentTargetDistance)
                .OrderByDescending(candidate => candidate.TargetDistance)
                .ThenByDescending(candidate => candidate.NearestEnemyDistance)
                .ThenByDescending(candidate => candidate.MovementCost)
                .ThenBy(candidate => candidate.Key, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public static EliotropePortalProgress SelectProgressingPlacement(
            int currentCastsToShot,
            IEnumerable<EliotropePortalProgress> candidates)
        {
            return (candidates ?? Enumerable.Empty<EliotropePortalProgress>())
                .Where(candidate => candidate != null
                    && candidate.CastsToShot >= 0
                    && candidate.CastsToShot < currentCastsToShot)
                .OrderBy(candidate => candidate.CastsToShot)
                .ThenByDescending(candidate => candidate.TacticalScore)
                .ThenBy(candidate => candidate.Key, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public static bool ShouldUseStrictProgress(
            int activePortalCount,
            int projectionGain,
            int targetDistanceGain)
        {
            if (projectionGain <= 0 && targetDistanceGain <= 0)
                return false;

            var placementFillsOrReplacesNetwork = activePortalCount >= 3;
            return !placementFillsOrReplacesNetwork
                || projectionGain > 0 && targetDistanceGain > 0;
        }

        public static bool ShouldPreferPortalRoute(int castsToShot)
        {
            return castsToShot > 0 && castsToShot <= 2;
        }

        public static bool ShouldMoveBeforePortalRoute(
            int castsToShot,
            int maximumVerifiedCasts)
        {
            return castsToShot >= 3 && castsToShot <= maximumVerifiedCasts;
        }

        public static bool ShouldExecutePortalRoute(
            int castsToShot,
            int maximumVerifiedCasts)
        {
            return castsToShot > 0 && castsToShot <= maximumVerifiedCasts;
        }

        public static bool ShouldReplaceFullNetworkPortal(
            bool hasImmediateShot,
            bool projectedLineHitsTarget,
            bool followingPlacementHasShot)
        {
            return hasImmediateShot
                || projectedLineHitsTarget
                || followingPlacementHasShot;
        }

        public static int ScoreStrictProgress(
            int projectionGain,
            int targetDistanceGain,
            bool castThroughPortal)
        {
            return Math.Max(0, targetDistanceGain) * 10000
                + Math.Max(0, projectionGain) * 1000
                + (castThroughPortal ? 100 : 0);
        }

        public static double ComputeDamageMultiplier(int castDistance)
        {
            return 1d + ((2d * Math.Max(0, castDistance) + 25d) / 100d);
        }

        public static bool ShouldContinueSetup(
            int activePortalCount,
            bool hasImmediateShot,
            bool improvesCurrentPlacement,
            bool hasFutureShot,
            bool improvesFollowingPlacement)
        {
            return activePortalCount >= 2
                && activePortalCount <= 4
                && (hasImmediateShot
                    || improvesCurrentPlacement
                    || hasFutureShot
                    || improvesFollowingPlacement);
        }

        public static bool ShouldAcceptVerifiedPortalSetup(
            bool hasImmediateShot,
            bool hasNextTurnShot,
            bool hasFutureShot,
            bool projectedLineHitsTarget)
        {
            return hasImmediateShot
                || hasNextTurnShot
                || hasFutureShot
                || projectedLineHitsTarget;
        }

        public static bool ShouldAcceptPortalSetup(
            int existingPortalCount,
            bool hasVerifiedPayoff)
        {
            // Portals 1-2 build the network itself: no payoff is required or
            // even possible yet (the first placement is always inactive until
            // the second one lands). From the third portal onward every
            // placement must show a verified payoff (immediate/next-turn/future
            // shot, or a projection line on the target). Free extension beyond
            // a working pair is what produced setup-heavy turns: 14 placements
            // for 2-4 routed shots in runtime, with the "extension" branch
            // spending turn after turn on portals no shot ever used.
            return existingPortalCount < 2 || hasVerifiedPayoff;
        }

        public static bool ShouldPreferImmediateOpeningShot(
            int existingPortalCount,
            bool hasImmediateShotCandidate,
            int remainingApAfterPlacement)
        {
            // When the second portal can unlock a same-turn routed hit, never
            // keep a setup-only pair that leaves only projected_miss.
            return existingPortalCount == 1
                && hasImmediateShotCandidate
                && remainingApAfterPlacement >= 2;
        }

        public static int GetMaxPortalCastsPerTurn(
            int activePortalCount,
            bool damageSucceededThisTurn,
            int defaultLimit,
            int buildLimit)
        {
            if (damageSucceededThisTurn || buildLimit < defaultLimit)
                return defaultLimit;

            // Some elements (Affliction/Water) need a full portal chain before
            // the projected exit lands on the target. Allow finishing that
            // build in one turn while AP remains and no routed shot landed.
            // Measured: capping this to the default limit did not reduce the
            // cross-turn placement spiral (the network persists anyway) and
            // halved Air's routed shots (14/6 -> 18/3) by slowing the build.
            return activePortalCount < buildLimit
                ? buildLimit
                : defaultLimit;
        }

        public static bool ShouldClosePortalAtTurnEnd(
            bool damageSucceeded,
            int activePortalCount)
        {
            // Keep at least two active portals online. Closing the second
            // portal after a direct-damage fallback leaves a dead network that
            // cannot route spells on the next turn.
            return damageSucceeded && activePortalCount >= 3;
        }

        /// <summary>
        /// Portal-only lock release (spec #159): the network is declared
        /// non-viable for THIS turn when no routed shot is feasible through
        /// the current network and no movement can open one. The caller has
        /// already simulated the movement phase before asking, so "not yet
        /// advanced toward the firing line" never releases the lock by
        /// itself — the move simulation is what proves the line cannot be
        /// opened.
        /// </summary>
        public static bool IsNetworkNonViableForDirectFallback(
            int routedShotOptions,
            int placementOptionsOpeningARoutedShot,
            int movementOptionsOpeningADirectShot,
            int availableAp)
        {
            // No AP left: the lock question is moot, spending nothing is the
            // only option — report viable so the caller keeps its behaviour
            // (the lock itself never creates a turn blanc, it just refuses
            // direct damage while a network might still be built next turn).
            if (availableAp <= 0)
                return false;

            // A routed shot exists this turn: network is the option, lock holds.
            if (routedShotOptions > 0)
                return false;

            // A placement this turn could open a routed shot: lock holds.
            if (placementOptionsOpeningARoutedShot > 0)
                return false;

            // Movement alone is not a network option. The caller may have
            // moved already and still needs the normal direct fallback to
            // consume AP when no routed shot or setup exists this turn.

            return true;
        }

        public static int CountPlacementOptionsForDirectFallback(
            bool hasRemainingSetup,
            bool currentNetworkPlacementExhausted)
        {
            return hasRemainingSetup && !currentNetworkPlacementExhausted ? 1 : 0;
        }

        public static bool ShouldRestartPlanningClock(
            string plannedNetworkSignature,
            string liveNetworkSignature)
        {
            return !string.Equals(
                plannedNetworkSignature ?? string.Empty,
                liveNetworkSignature ?? string.Empty,
                StringComparison.Ordinal);
        }

        public static uint ScoreOpeningCandidateOrder(
            int existingPortalCount,
            uint casterDistance,
            uint targetDistance,
            uint nearestPortalDistance)
        {
            // First portal must stay castable from the current cell.
            if (existingPortalCount == 0)
                return casterDistance;

            // Second portal must advance the chain toward the target while
            // remaining reachable. A pure caster-distance order parks both
            // portals near the Eliotrope and never forms a firing line.
            if (existingPortalCount == 1)
                return targetDistance * 3u + casterDistance + nearestPortalDistance;

            return existingPortalCount >= 4
                ? Math.Min(targetDistance * 2u, casterDistance + targetDistance)
                : targetDistance;
        }

        public static bool ShouldCompleteBrokenActiveNetwork(
            int activePortalCount,
            bool isAtServerLimit,
            bool canReplaceServerRemovalCandidate)
        {
            return activePortalCount < 2
                && (!isAtServerLimit || canReplaceServerRemovalCandidate);
        }

        public static bool ShouldSearchPortalDamageWithMovement(
            bool foundWithoutMovement,
            int remainingMp)
        {
            return !foundWithoutMovement && remainingMp > 0;
        }

        public static double ScoreOpeningAnchor(
            int existingPortalCount,
            uint targetDistance)
        {
            return existingPortalCount == 0
                ? targetDistance * 20d
                : -targetDistance * 45d;
        }

        public static bool ShouldMoveToNetworkPosition(
            bool hasRoutedShot,
            bool hasVerifiedRebuild,
            int currentTargetDistance,
            int destinationTargetDistance)
        {
            var decision = s_decisionModule.Plan(new EliotropeTurnSnapshot
            {
                MovementDestinationCellId = 0,
                HasRoutedShot = hasRoutedShot,
                HasVerifiedRebuild = hasVerifiedRebuild,
                CurrentTargetDistance = currentTargetDistance,
                DestinationTargetDistance = destinationTargetDistance
            });

            return decision.Kind == EliotropeTurnDecisionKind.MoveForImmediateRoute
                || decision.Kind == EliotropeTurnDecisionKind.MoveForVerifiedNextRoute;
        }

        public static bool ShouldAllowSharedMovement(
            int activePortalCount,
            bool damageSucceeded,
            int minimumNetworkDistance,
            int currentTargetDistance,
            int destinationTargetDistance)
        {
            return activePortalCount < 2
                || damageSucceeded
                || destinationTargetDistance >= currentTargetDistance;
        }
    }

    public sealed class EliotropePortalRetreatCandidate
    {
        public EliotropePortalRetreatCandidate(
            string key,
            int movementCost,
            int targetDistance,
            int nearestEnemyDistance)
        {
            Key = key ?? string.Empty;
            MovementCost = movementCost;
            TargetDistance = targetDistance;
            NearestEnemyDistance = nearestEnemyDistance;
        }

        public string Key { get; private set; }
        public int MovementCost { get; private set; }
        public int TargetDistance { get; private set; }
        public int NearestEnemyDistance { get; private set; }
    }

    public sealed class EliotropePortalProgress
    {
        public EliotropePortalProgress(string key, int castsToShot, double tacticalScore)
        {
            Key = key ?? string.Empty;
            CastsToShot = castsToShot;
            TacticalScore = tacticalScore;
        }

        public string Key { get; private set; }
        public int CastsToShot { get; private set; }
        public double TacticalScore { get; private set; }
    }

    public enum EliotropeEmergencyTraversalStatus
    {
        None,
        Pending,
        Traversed,
        Invalidated
    }

    public sealed class EliotropeEmergencyTraversalIntent
    {
        public EliotropeEmergencyTraversalIntent(
            short entryCellId,
            short exitCellId,
            string networkSignature,
            double targetId,
            int exitEnemyDistance)
        {
            EntryCellId = entryCellId;
            ExitCellId = exitCellId;
            NetworkSignature = networkSignature ?? string.Empty;
            TargetId = targetId;
            ExitEnemyDistance = exitEnemyDistance;
        }

        public short EntryCellId { get; private set; }
        public short ExitCellId { get; private set; }
        public string NetworkSignature { get; private set; }
        public double TargetId { get; private set; }
        public int ExitEnemyDistance { get; private set; }
    }

    public sealed class EliotropeCombatMemory
    {
        private const int MaxPositionOnlyMovesPerNetwork = 2;
        private readonly HashSet<short> m_visitedPositionCellIds = new HashSet<short>();
        private readonly HashSet<short> m_rejectedPositionCellIds = new HashSet<short>();
        private double? m_movementTargetId;
        private string m_movementNetworkSignature;
        private int m_positionOnlyMovementCount;
        private readonly HashSet<short> m_neutralizedPortalCellIds = new HashSet<short>();
        private double? m_neutralizedTargetId;
        private EliotropeEmergencyTraversalIntent m_emergencyTraversal;

        public double? TargetId { get; set; }
        public string LastNetworkSignature { get; set; }
        public int? PlannedReplacementPortalId { get; set; }
        public short? PlannedPositionCellId { get; set; }
        public string Reason { get; set; }
        public bool HasEmergencyTraversal => m_emergencyTraversal != null;
        public EliotropeEmergencyTraversalIntent EmergencyTraversal => m_emergencyTraversal;

        private string m_lastTurnEndSignature;
        private string m_turnBeforeLastSignature;
        private bool m_lastTurnEndedWithPlacementOnly;
        private bool m_turnBeforeLastEndedWithPlacementOnly;

        /// <summary>
        /// Called once per turn by the executor when the turn ends: records
        /// whether the turn placed portals without any routed damage, keyed by
        /// the network signature live at turn end.
        /// </summary>
        public void RecordTurnEnd(string networkSignature, bool placedWithoutRoutedDamage)
        {
            m_turnBeforeLastSignature = m_lastTurnEndSignature;
            m_turnBeforeLastEndedWithPlacementOnly = m_lastTurnEndedWithPlacementOnly;
            m_lastTurnEndSignature = networkSignature ?? string.Empty;
            m_lastTurnEndedWithPlacementOnly = placedWithoutRoutedDamage;
        }

        public bool ShouldLockChainAgainstSpiral(bool isAtServerLimit)
        {
            return EliotropeChainBlueprint.ShouldLockChainAgainstSpiral(
                m_lastTurnEndedWithPlacementOnly,
                m_turnBeforeLastEndedWithPlacementOnly,
                isAtServerLimit);
        }

        public void PlanEmergencyTraversal(
            short entryCellId,
            short exitCellId,
            string networkSignature,
            double targetId,
            int exitEnemyDistance)
        {
            m_emergencyTraversal = new EliotropeEmergencyTraversalIntent(
                entryCellId,
                exitCellId,
                networkSignature,
                targetId,
                exitEnemyDistance);
        }

        public EliotropeEmergencyTraversalStatus ObserveEmergencyTraversal(
            short currentCellId,
            string networkSignature,
            double targetId,
            IEnumerable<short> activePortalCellIds,
            int currentEnemyDistance,
            int exitEnemyDistance)
        {
            if (m_emergencyTraversal == null)
                return EliotropeEmergencyTraversalStatus.None;

            // A real portal traversal disables its entry and exit immediately.
            // Observe the reached exit before treating that network change as
            // an invalid pending route.
            if (currentCellId == m_emergencyTraversal.ExitCellId)
            {
                m_emergencyTraversal = null;
                return EliotropeEmergencyTraversalStatus.Traversed;
            }

            var activeCells = new HashSet<short>(
                activePortalCellIds ?? Enumerable.Empty<short>());
            var invalid = !string.Equals(
                    m_emergencyTraversal.NetworkSignature,
                    networkSignature ?? string.Empty,
                    StringComparison.Ordinal)
                || m_emergencyTraversal.TargetId != targetId
                || !activeCells.Contains(m_emergencyTraversal.EntryCellId)
                || !activeCells.Contains(m_emergencyTraversal.ExitCellId)
                || exitEnemyDistance <= currentEnemyDistance;
            if (invalid)
            {
                m_emergencyTraversal = null;
                return EliotropeEmergencyTraversalStatus.Invalidated;
            }

            return EliotropeEmergencyTraversalStatus.Pending;
        }

        /// <summary>
        /// A portal setup move is useful once for a stable target/network.
        /// If the next turn still has the same network and target, walking to
        /// another setup cell is not progress anymore: the controller must
        /// attack, replace a portal, or close the turn with a real reason.
        /// </summary>
        public int PositionOnlyMovementCount => m_positionOnlyMovementCount;

        public bool CanUsePositionOnlyMovement(double targetId, string networkSignature)
        {
            SynchronizeMovementContext(targetId, networkSignature);
            return m_positionOnlyMovementCount < MaxPositionOnlyMovesPerNetwork;
        }

        public bool CanNeutralizePortal(
            double targetId,
            string networkSignature,
            short portalCellId)
        {
            SynchronizeNeutralizationTarget(targetId);
            return !m_neutralizedPortalCellIds.Contains(portalCellId);
        }

        public void RecordPositionOnlyMovement(
            double targetId,
            string networkSignature,
            short sourceCellId,
            short destinationCellId)
        {
            SynchronizeMovementContext(targetId, networkSignature);
            m_visitedPositionCellIds.Add(sourceCellId);
            m_visitedPositionCellIds.Add(destinationCellId);
            PlannedPositionCellId = destinationCellId;
            m_positionOnlyMovementCount++;
        }

        public void RecordNeutralization(
            double targetId,
            string networkSignature,
            short portalCellId)
        {
            SynchronizeNeutralizationTarget(targetId);
            m_neutralizedPortalCellIds.Add(portalCellId);
        }

        public bool CanVisitPosition(double targetId, string networkSignature, short cellId)
        {
            SynchronizeMovementContext(targetId, networkSignature);
            return !m_visitedPositionCellIds.Contains(cellId)
                && !m_rejectedPositionCellIds.Contains(cellId);
        }

        public void RecordRejectedMovement(
            double targetId,
            string networkSignature,
            short destinationCellId)
        {
            SynchronizeMovementContext(targetId, networkSignature);
            m_rejectedPositionCellIds.Add(destinationCellId);
        }

        public void RecordMovement(
            double targetId,
            string networkSignature,
            short sourceCellId,
            short destinationCellId)
        {
            SynchronizeMovementContext(targetId, networkSignature);
            m_visitedPositionCellIds.Add(sourceCellId);
            m_visitedPositionCellIds.Add(destinationCellId);
            PlannedPositionCellId = destinationCellId;
            // A routed hit is real progress. It permits a fresh setup move if
            // the target survives and the same network is still useful.
            m_positionOnlyMovementCount = 0;
            m_neutralizedPortalCellIds.Clear();
        }

        private void SynchronizeMovementContext(double targetId, string networkSignature)
        {
            var normalizedSignature = networkSignature ?? string.Empty;
            if (m_movementTargetId == targetId
                && string.Equals(m_movementNetworkSignature, normalizedSignature, StringComparison.Ordinal))
            {
                return;
            }

            m_visitedPositionCellIds.Clear();
            m_rejectedPositionCellIds.Clear();
            m_movementTargetId = targetId;
            m_movementNetworkSignature = normalizedSignature;
            PlannedPositionCellId = null;
            m_positionOnlyMovementCount = 0;
        }

        private void SynchronizeNeutralizationTarget(double targetId)
        {
            if (m_neutralizedTargetId.HasValue
                && m_neutralizedTargetId.Value == targetId)
            {
                return;
            }

            m_neutralizedTargetId = targetId;
            m_neutralizedPortalCellIds.Clear();
        }
    }

    public sealed class EliotropeTurnPlan
    {
        public EliotropeTurnPlan(string networkSignature)
        {
            NetworkSignature = networkSignature ?? string.Empty;
            PlanningClock = Stopwatch.StartNew();
        }

        public double? TargetId { get; set; }
        public int CreatedRound { get; set; }
        public string NetworkSignature { get; set; }
        public string Reason { get; set; }
        public int ReplanCount { get; set; }
        public bool EndTurnFallbackAttempted { get; set; }
        public Stopwatch PlanningClock { get; private set; }

        public void BeginRound(int round, string networkSignature)
        {
            CreatedRound = round;
            NetworkSignature = networkSignature ?? string.Empty;
            ReplanCount = 0;
            EndTurnFallbackAttempted = false;
            PlanningClock = Stopwatch.StartNew();
        }

        public void RefreshNetwork(string networkSignature)
        {
            NetworkSignature = networkSignature ?? string.Empty;
            ReplanCount++;
            PlanningClock.Restart();
        }

        public void RestartPlanningClock()
        {
            PlanningClock.Restart();
        }
    }
}

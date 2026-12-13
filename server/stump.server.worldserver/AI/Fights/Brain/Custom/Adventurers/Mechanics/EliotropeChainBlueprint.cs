using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    /// <summary>
    /// Pure chain planner for the Eliotrope portal network.
    ///
    /// The server links portals with a greedy nearest-neighbor walk from the
    /// entry (<c>FightPortalsManager.GetLinks</c>). Placing a portal "in the
    /// middle" of an existing chain re-scrambles every link, which is the
    /// measured cross-turn spiral: the route verified on pass N dies on pass
    /// N+1 because the topology changed under it.
    ///
    /// A chain plan is therefore append-only: portals are added at the far end
    /// of the chain only, and every prefix must reproduce itself exactly under
    /// the greedy walk. The plan records at which prefix length the chain can
    /// first fire at the target, so the controller builds toward the earliest
    /// possible shot instead of fortifying pose after pose.
    /// </summary>
    public static class EliotropeChainBlueprint
    {
        public const int MaxChainLength = 4;

        /// <summary>
        /// True when the greedy nearest-neighbor walk starting from the first
        /// cell of the prefix visits exactly the prefix cells in order.
        /// </summary>
        public static bool IsPrefixStable(IReadOnlyList<short> orderedChain, int prefixLength)
        {
            if (orderedChain == null
                || prefixLength < 2
                || prefixLength > orderedChain.Count)
                return false;

            var start = new MapPoint(orderedChain[0]);
            var checkPoints = orderedChain
                .Take(prefixLength)
                .Select(cellId => new MapPoint(cellId))
                .ToList();
            var walk = PortalRouting.GetLinks(start, checkPoints);
            if (walk.Count < prefixLength)
                return false;

            for (var index = 0; index < prefixLength; index++)
            {
                if (walk[index] != orderedChain[index])
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Chain candidates that keep the current chain prefix-stable when
        /// appended at the end. An append is kept when it advances the chain
        /// end toward the target (strictly closer, or equal while still
        /// reducing the anchor-to-target line).
        /// </summary>
        public static IEnumerable<short> EnumerateChainAppends(
            IReadOnlyList<short> orderedChain,
            IEnumerable<short> freeCellIds,
            short targetCellId,
            int maxChainLength = MaxChainLength)
        {
            if (orderedChain == null
                || orderedChain.Count == 0
                || freeCellIds == null
                || orderedChain.Count >= maxChainLength)
                yield break;

            var chainEnd = new MapPoint(orderedChain[orderedChain.Count - 1]);
            var endToTarget = chainEnd.ManhattanDistanceTo(new MapPoint(targetCellId));
            var known = new HashSet<short>(orderedChain);

            foreach (var candidate in freeCellIds)
            {
                if (known.Contains(candidate))
                    continue;

                var candidateToTarget = new MapPoint(candidate)
                    .ManhattanDistanceTo(new MapPoint(targetCellId));
                if (candidateToTarget >= endToTarget)
                    continue;

                var extended = orderedChain.Concat(new[] { candidate }).ToArray();
                if (!IsPrefixStable(extended, extended.Length))
                    continue;

                yield return candidate;
            }
        }

        /// <summary>
        /// Ordered anchor ranking for the first portal of a chain: the anchor
        /// must be castable now and far from the target, so later appends
        /// advance toward it (ScoreOpeningAnchor contract).
        /// </summary>
        public static IEnumerable<short> OrderAnchors(
            IEnumerable<short> candidateCellIds,
            short casterCellId,
            short targetCellId)
        {
            if (candidateCellIds == null)
                yield break;

            var caster = new MapPoint(casterCellId);
            var target = new MapPoint(targetCellId);
            foreach (var candidate in candidateCellIds
                .Distinct()
                .OrderByDescending(cellId =>
                {
                    var point = new MapPoint(cellId);
                    return point.ManhattanDistanceTo(target) * 20d
                        - point.ManhattanDistanceTo(caster) * 1d;
                })
                .ThenBy(cellId => cellId))
            {
                yield return candidate;
            }
        }

        /// <summary>
        /// Progress score of a chain toward the target: shortest portal-to-
        /// target distance first, then chain length (fewer placements to keep
        /// alive), then stable cell order for determinism.
        /// </summary>
        public static double ScoreChainProgress(
            IReadOnlyList<short> orderedChain,
            short targetCellId)
        {
            if (orderedChain == null || orderedChain.Count == 0)
                return double.MinValue;

            var target = new MapPoint(targetCellId);
            var nearest = orderedChain
                .Select(cellId => new MapPoint(cellId).ManhattanDistanceTo(target))
                .Min();
            return -nearest * 100d - orderedChain.Count * 5d;
        }

        /// <summary>
        /// Locked-chain guard: two consecutive turns placed portals without a
        /// routed shot while the network was already at the server limit.
        /// Opening builds (network still growing) are exempt: placement-only
        /// turns are legitimate there. The end geometry never repeats during
        /// a spiral (each turn replaces portals), so geometry equality must
        /// not be part of the condition.
        /// </summary>
        public static bool ShouldLockChainAgainstSpiral(
            bool lastTurnPlacedWithoutRoutedDamage,
            bool turnBeforePlacedWithoutRoutedDamage,
            bool isAtServerLimit)
        {
            return lastTurnPlacedWithoutRoutedDamage
                && turnBeforePlacedWithoutRoutedDamage
                && isAtServerLimit;
        }

        /// <summary>
        /// March mode: the network is full, no shot exists, and every portal
        /// is farther from the target than the caster itself — the network
        /// trails behind the caster. Casting into a trailing network makes
        /// the spell exit backward (measured in prod: portals 186-288, caster
        /// ~300, target 401, projections landing at 158-243), so the only
        /// useful action is marching the chain forward: place the closest
        /// castable cell toward the target and let the server evict the
        /// trailing end, twice per turn.
        /// </summary>
        public static bool ShouldMarchInsteadOfCast(
            bool isAtServerLimit,
            int casterTargetDistance,
            int nearestPortalTargetDistance)
        {
            return isAtServerLimit
                && casterTargetDistance < int.MaxValue
                && nearestPortalTargetDistance > casterTargetDistance;
        }

        /// <summary>
        /// The march placement: among the castable cells, the one strictly
        /// closer to the target than the caster, then closest to the caster
        /// (each march step is short and keeps the line), then lowest id.
        /// </summary>
        public static short? SelectMarchCell(
            IEnumerable<short> castableCellIds,
            short casterCellId,
            short targetCellId)
        {
            if (castableCellIds == null)
                return null;

            var caster = new MapPoint(casterCellId);
            var target = new MapPoint(targetCellId);
            var casterDistance = caster.ManhattanDistanceTo(target);
            return castableCellIds
                .Distinct()
                .Select(cellId => new MapPoint(cellId))
                .Where(point => point.CellId != casterCellId
                    && point.ManhattanDistanceTo(target) < casterDistance)
                .OrderBy(point => point.ManhattanDistanceTo(caster))
                .ThenBy(point => point.ManhattanDistanceTo(target))
                .ThenBy(point => point.CellId)
                .Select(point => (short?)point.CellId)
                .FirstOrDefault();
        }
    }
}

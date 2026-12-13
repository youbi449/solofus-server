using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerTurnPlan
    {
        public AdventurerTurnPlan(
            Cell moveCell,
            IEnumerable<AdventurerCandidate> actions,
            int plannedApCost,
            int plannedMpCost,
            double score,
            bool shouldPositionAtEnd = false,
            double estimatedDamage = 0d,
            bool searchTruncated = false)
        {
            MoveCell = moveCell;
            Actions = (actions ?? Enumerable.Empty<AdventurerCandidate>()).ToArray();
            PlannedApCost = plannedApCost;
            PlannedMpCost = plannedMpCost;
            Score = score;
            ShouldPositionAtEnd = shouldPositionAtEnd;
            EstimatedDamage = estimatedDamage;
            SearchTruncated = searchTruncated;
        }

        public Cell MoveCell { get; }

        public IReadOnlyList<AdventurerCandidate> Actions { get; }

        public int PlannedApCost { get; }

        public int PlannedMpCost { get; }

        public double Score { get; }

        public double EstimatedDamage { get; }

        public bool SearchTruncated { get; }

        public bool ShouldPositionAtEnd { get; }

        public bool HasMovement => MoveCell != null && PlannedMpCost > 0;

        public bool HasActions => Actions.Count > 0;

        public bool AllowUnsafeMovement => Actions.Any(action => action != null
            && action.MoveCell != null
            && action.AllowUnsafeActionMove);

        public AdventurerTurnPlan WithFinalPositioning()
        {
            return new AdventurerTurnPlan(
                MoveCell,
                Actions,
                PlannedApCost,
                PlannedMpCost,
                Score,
                true,
                EstimatedDamage,
                SearchTruncated);
        }

        public AdventurerTurnPlan WithSearchTruncated()
        {
            return new AdventurerTurnPlan(
                MoveCell,
                Actions,
                PlannedApCost,
                PlannedMpCost,
                Score,
                ShouldPositionAtEnd,
                EstimatedDamage,
                true);
        }
    }
}

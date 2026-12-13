using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingPlan
    {
        public KitingPlan(
            Spell spell,
            FightActor target,
            Cell targetCell,
            Cell castCell,
            Path moveBeforeCast,
            int distanceToTarget,
            int desiredEndRange,
            KitingSafetyPolicy safetyPolicy,
            double score,
            string reason)
        {
            Spell = spell;
            Target = target;
            TargetCell = targetCell;
            CastCell = castCell;
            MoveBeforeCast = moveBeforeCast;
            DistanceToTarget = distanceToTarget;
            DesiredEndRange = desiredEndRange;
            SafetyPolicy = safetyPolicy;
            Score = score;
            Reason = reason;
        }

        public Spell Spell { get; }
        public FightActor Target { get; }
        public Cell TargetCell { get; }
        public Cell CastCell { get; }
        public Path MoveBeforeCast { get; }
        public int DistanceToTarget { get; }
        public int DesiredEndRange { get; }
        public KitingSafetyPolicy SafetyPolicy { get; }
        public double Score { get; }
        public string Reason { get; }
    }
}

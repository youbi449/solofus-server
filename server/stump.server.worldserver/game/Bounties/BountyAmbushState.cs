using System;

namespace Stump.Server.WorldServer.Game.Bounties
{
    internal enum BountyAmbushStep { Waiting, Warning, Arrival, Attack, Fighting }

    // Per encounter, advanced only on the character's area thread.
    internal sealed class BountyAmbushState
    {
        internal int AreaId { get; }
        internal int WarningsRemaining { get; private set; }
        internal DateTime DueAt { get; private set; }
        internal BountyAmbushStep Step { get; private set; }

        internal BountyAmbushState(int areaId, DateTime dueAt, int warningCount)
        {
            if (warningCount < 2 || warningCount > 3)
                throw new ArgumentOutOfRangeException(nameof(warningCount));
            AreaId = areaId;
            DueAt = dueAt;
            WarningsRemaining = warningCount;
        }

        internal bool CanContinueInArea(int areaId) => AreaId == areaId;

        internal void FollowToNextMap(DateTime now)
        {
            if (Step != BountyAmbushStep.Arrival) return;
            Step = BountyAmbushStep.Warning;
            DueAt = now;
        }

        internal BountyAmbushStep Advance(DateTime now, bool available, TimeSpan delay)
        {
            if (!available || now < DueAt || Step == BountyAmbushStep.Fighting)
                return BountyAmbushStep.Waiting;
            if (WarningsRemaining > 0)
            {
                WarningsRemaining--;
                Step = BountyAmbushStep.Warning;
            }
            else if (Step != BountyAmbushStep.Arrival)
                Step = BountyAmbushStep.Arrival;
            else
                Step = BountyAmbushStep.Fighting;
            DueAt = now + delay;
            return Step == BountyAmbushStep.Fighting ? BountyAmbushStep.Attack : Step;
        }
    }
}

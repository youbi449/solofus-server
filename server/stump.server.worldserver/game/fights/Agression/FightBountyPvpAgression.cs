using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Fights
{
    public class FightBountyPvpAgression : Fight<FightBountyPvpTargetTeam, FightPlayerTeam>
    {
        public FightBountyPvpAgression(int id, Map fightMap, FightBountyPvpTargetTeam defendersTeam, FightPlayerTeam challengersTeam)
            : base(id, fightMap, defendersTeam, challengersTeam)
        {
        }

        public override FightTypeEnum FightType
        {
            get { return FightTypeEnum.FIGHT_TYPE_AGRESSION; }
        }

        public override bool IsPvP
        {
            get { return true; }
        }

        public override bool IsMultiAccountRestricted
        {
            get { return true; }
        }

        public int BountySlotId { get; set; }

        public int BountyOwnerId { get; set; }

        internal BountySlotRecord AmbushRewardContract { get; set; }

        public override void StartPlacement()
        {
            base.StartPlacement();
            m_placementTimer = Map.Area.CallDelayed(FightConfiguration.PlacementPhaseTime, StartFighting);
        }

        public override void StartFighting()
        {
            if (m_placementTimer != null)
                m_placementTimer.Dispose();

            base.StartFighting();
        }

        public override TimeSpan GetPlacementTimeLeft()
        {
            var timeLeft = FightConfiguration.PlacementPhaseTime - (DateTime.Now - CreationTime).TotalMilliseconds;
            return TimeSpan.FromMilliseconds(Math.Max(0, timeLeft));
        }

        protected override List<IFightResult> GetResults()
        {
            var results = GetFightersAndLeavers()
                .Where(entry => entry.HasResult)
                .Select(fighter => fighter.GetFightResult())
                .ToList();

            AddBountyPvpRewardToWinner(results);

            return results;
        }

        private void AddBountyPvpRewardToWinner(List<IFightResult> results)
        {
            if ((BountySlotId <= 0 && AmbushRewardContract == null) || Winners != ChallengersTeam)
                return;

            var slot = AmbushRewardContract ?? BountySlotManager.Instance.GetSlotById(BountySlotId);
            if (slot == null || slot.Status != BountySlotStatus.Active)
                return;

            var winnerResult = results.OfType<FightPlayerResult>()
                .FirstOrDefault(result => result.Character.Id == BountyOwnerId);
            if (winnerResult == null)
                return;

            BountyPvpTargetManager.ApplyWinnerFightResult(winnerResult, slot);
        }

        protected override void ApplyResults()
        {
            foreach (var fightResult in Results)
                fightResult.Apply();
        }

        protected override void SendGameFightJoinMessage(CharacterFighter fighter)
        {
            ContextHandler.SendGameFightJoinMessage(
                fighter.Character.Client,
                CanCancelFight(),
                true,
                IsStarted,
                IsStarted ? 0 : (int)GetPlacementTimeLeft().TotalMilliseconds / 100,
                FightType);
        }

        protected override bool CanCancelFight()
        {
            return false;
        }
    }
}

using System;
using System.Collections.Generic;
using Stump.Core.Timers;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps;

namespace Stump.Server.WorldServer.Game.Fights
{
    /// <summary>
    /// Real, spectatable PvM fight driven only by a population Adventurer AI.
    /// This fight never creates rewards, challenges or idols.
    /// </summary>
    public sealed class FightPopulationPvM : Fight<FightMonsterTeam, FightPopulationTeam>
    {
        private readonly int m_maxDurationMs;
        private readonly int m_placementDurationMs;
        private TimedTimerEntry m_durationTimer;

        public FightPopulationPvM(int id, Map map, FightMonsterTeam defendersTeam,
            FightPopulationTeam challengersTeam, int maxDurationSeconds, int placementSeconds)
            : base(id, map, defendersTeam, challengersTeam)
        {
            m_maxDurationMs = Math.Max(30, maxDurationSeconds) * 1000;
            m_placementDurationMs = Math.Max(3, placementSeconds) * 1000;
        }

        public override FightTypeEnum FightType => FightTypeEnum.FIGHT_TYPE_PvM;

        public override bool IsPvP => false;

        public override void StartPlacement()
        {
            base.StartPlacement();

            // Keep the challenge blade visible briefly, then let both AIs play.
            m_placementTimer = Map.Area.CallDelayed(m_placementDurationMs, StartFighting);
        }

        public override void StartFighting()
        {
            m_placementTimer?.Dispose();
            m_placementTimer = null;

            ActiveIdols.Clear();
            base.StartFighting();

            m_durationTimer = Map.Area.CallDelayed(m_maxDurationMs, () =>
            {
                if (State != FightState.Ended)
                    EndFight();
            });
        }

        protected override List<IFightResult> GetResults()
        {
            // Empty by design: no XP, kamas, items or transfer to a fake owner.
            return new List<IFightResult>();
        }

        protected override void OnCompanionAdded(CompanionActor fighter)
        {
            // The population combatant has no client. Spectators receive the full
            // current fight state when they join through the normal spectator path.
        }

        protected override bool CanCancelFight() => false;

        internal void AbortCreation()
        {
            Dispose();
        }

        protected override void OnDisposed()
        {
            m_placementTimer?.Dispose();
            m_placementTimer = null;
            m_durationTimer?.Dispose();
            m_durationTimer = null;
            base.OnDisposed();
        }
    }
}

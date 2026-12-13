using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public sealed class AdventurerTeamCoordinatorRegistry
    {
        public static readonly AdventurerTeamCoordinatorRegistry Instance =
            new AdventurerTeamCoordinatorRegistry();

        private readonly object m_sync = new object();
        private readonly ConditionalWeakTable<IFight, FightEntry> m_fights =
            new ConditionalWeakTable<IFight, FightEntry>();

        public AdventurerTeamCoordinator GetOrCreate(IFight fight, TeamEnum teamId)
        {
            if (fight == null)
                throw new ArgumentNullException(nameof(fight));

            lock (m_sync)
            {
                FightEntry entry;
                if (!m_fights.TryGetValue(fight, out entry))
                {
                    entry = new FightEntry();
                    Action<IFight> ended = null;
                    ended = endedFight => Release(endedFight, ended);
                    entry.FightEnded = ended;
                    m_fights.Add(fight, entry);
                    fight.FightEnded += ended;
                }

                return entry.Coordinators.GetOrAdd(
                    teamId,
                    ignored => new AdventurerTeamCoordinator());
            }
        }

        private void Release(IFight fight, Action<IFight> handler)
        {
            if (fight == null)
                return;

            lock (m_sync)
            {
                if (handler != null)
                    fight.FightEnded -= handler;
                m_fights.Remove(fight);
            }
        }

        private sealed class FightEntry
        {
            public ConcurrentDictionary<TeamEnum, AdventurerTeamCoordinator> Coordinators { get; } =
                new ConcurrentDictionary<TeamEnum, AdventurerTeamCoordinator>();

            public Action<IFight> FightEnded { get; set; }
        }
    }
}

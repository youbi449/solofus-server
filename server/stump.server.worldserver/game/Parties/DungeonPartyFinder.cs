using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Database.Dungeon;

namespace Stump.Server.WorldServer.Game.Parties
{
    /// <summary>
    /// Recherche d'équipe de donjon (2.73) : un joueur s'inscrit pour 1 à 10 donjons, les autres écoutent la salle d'un donjon
    /// (liste + mises à jour) et l'invitent. Tout est en mémoire, retiré à la déconnexion.
    /// </summary>
    public class DungeonPartyFinder : Singleton<DungeonPartyFinder>
    {
        public const int MaxRegistrations = (int)Stump.DofusProtocol.Enums.Custom.ProtocolConstantsEnum.MAX_DUNGEON_REGISTER;

        readonly object m_lock = new object();
        HashSet<ushort> m_dungeons;
        readonly Dictionary<Character, HashSet<ushort>> m_registered = new Dictionary<Character, HashSet<ushort>>();
        readonly Dictionary<Character, ushort> m_listeners = new Dictionary<Character, ushort>();

        public static DungeonPartyFinderPlayer ToNetwork(Character character)
            => new DungeonPartyFinderPlayer((ulong)character.Id, character.Name, (sbyte)character.BreedId, character.Sex == SexTypeEnum.SEX_FEMALE, (ushort)character.Level);

        HashSet<ushort> Dungeons
        {
            get
            {
                lock (m_lock)
                    return m_dungeons ?? (m_dungeons = new HashSet<ushort>(WorldServer.Instance.DBAccessor.Database
                        .Fetch<TeamSearchDungeonRecord>(TeamSearchDungeonRelator.FetchQuery).Select(x => (ushort)x.Id)));
            }
        }

        public bool IsDungeon(int dungeonId) => dungeonId > 0 && dungeonId <= ushort.MaxValue && Dungeons.Contains((ushort)dungeonId);

        public ushort[] AvailableDungeons(Character character) => Dungeons.OrderBy(x => x).ToArray();

        public ushort[] GetRegistered(Character character)
        {
            lock (m_lock)
                return m_registered.TryGetValue(character, out var ids) ? ids.OrderBy(x => x).ToArray() : new ushort[0];
        }

        /// <summary>Inscription (liste vide = désinscription). Renvoie faux si un donjon est inconnu ou s'il y en a trop.</summary>
        public bool Register(Character character, ushort[] dungeonIds)
        {
            var wanted = new HashSet<ushort>(dungeonIds ?? new ushort[0]);
            if (wanted.Count > MaxRegistrations || wanted.Any(x => !IsDungeon(x)))
                return false;

            HashSet<ushort> before;
            lock (m_lock)
            {
                before = m_registered.TryGetValue(character, out var old) ? old : new HashSet<ushort>();
                if (wanted.Count == 0)
                    m_registered.Remove(character);
                else
                    m_registered[character] = wanted;
            }

            foreach (var dungeonId in wanted.Except(before))
                NotifyListeners(dungeonId, new[] { ToNetwork(character) }, new ulong[0]);
            foreach (var dungeonId in before.Except(wanted))
                NotifyListeners(dungeonId, new DungeonPartyFinderPlayer[0], new ulong[] { (ulong)character.Id });

            return true;
        }

        /// <summary>Écoute la salle d'un donjon (0 = arrêt). Renvoie faux pour un donjon inconnu.</summary>
        public bool Listen(Character character, ushort dungeonId)
        {
            if (dungeonId == 0)
            {
                lock (m_lock)
                    m_listeners.Remove(character);
                return true;
            }

            if (!IsDungeon(dungeonId))
                return false;

            DungeonPartyFinderPlayer[] players;
            lock (m_lock)
            {
                m_listeners[character] = dungeonId;
                players = m_registered.Where(x => x.Value.Contains(dungeonId) && x.Key != character).Select(x => ToNetwork(x.Key)).ToArray();
            }

            character.Client.Send(new DungeonPartyFinderRoomContentMessage(dungeonId, players));
            return true;
        }

        public void Remove(Character character)
        {
            HashSet<ushort> before;
            lock (m_lock)
            {
                m_listeners.Remove(character);
                if (!m_registered.TryGetValue(character, out before))
                    return;
                m_registered.Remove(character);
            }

            foreach (var dungeonId in before)
                NotifyListeners(dungeonId, new DungeonPartyFinderPlayer[0], new ulong[] { (ulong)character.Id });
        }

        void NotifyListeners(ushort dungeonId, DungeonPartyFinderPlayer[] added, ulong[] removed)
        {
            Character[] listeners;
            lock (m_lock)
                listeners = m_listeners.Where(x => x.Value == dungeonId).Select(x => x.Key).ToArray();

            foreach (var listener in listeners)
                listener.Client?.Send(new DungeonPartyFinderRoomContentUpdateMessage(dungeonId, added, removed));
        }
    }
}

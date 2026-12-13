using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database;
using Stump.Server.WorldServer.Database.Alliances;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Alliances.Prisms
{
    /// <summary>Resultat d'une pose de prisme.</summary>
    public enum PrismPlaceResult
    {
        Ok,
        SubAreaTaken,
        NoSubArea,
        NoAlliance,
    }

    public enum PrismAttackError
    {
        Ok,
        NoPrism,
        NoAlliance,
        OwnPrism,
        Level,
        State,
        AlreadyFighting,
        Busy,
    }

    /// <summary>
    /// Prismes d'alliance 2.73 : un seul prisme par sous-zone, pose sur une carte (acteur PrismNpc), diffuse a tous les joueurs
    /// (PrismsList / PrismAddOrUpdate / PrismRemove), enregistre dans alliance_prisms.
    /// </summary>
    public class PrismManager : DataManager<PrismManager>, ISaveable
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        readonly object m_lock = new object();
        readonly Dictionary<int, PrismNpc> m_prisms = new Dictionary<int, PrismNpc>(); // sous-zone -> prisme
        readonly List<AlliancePrismRecord> m_deleted = new List<AlliancePrismRecord>();

        [Initialization(InitializationPass.Eighth)]
        public override void Initialize()
        {
            foreach (var record in Database.Query<AlliancePrismRecord>(AlliancePrismRelator.FetchQuery))
            {
                var alliance = AllianceManager.Instance.GetAlliance(record.AllianceId);
                var map = World.Instance.GetMap(record.MapId);

                if (alliance == null || map == null || map.Cells.Length <= record.CellId)
                {
                    logger.Warn($"[Prism] Prisme {record.Id} ignore : alliance {record.AllianceId} ou carte {record.MapId} introuvable");
                    m_deleted.Add(record);
                    continue;
                }

                Spawn(record, alliance, map);
            }

            World.Instance.RegisterSaveableInstance(this);
        }

        PrismNpc Spawn(AlliancePrismRecord record, Alliance alliance, Map map)
        {
            var position = new ObjectPosition(map, map.Cells[record.CellId], (DirectionsEnum)record.Direction);
            var prism = new PrismNpc(record, alliance, position, map.GetNextContextualId());

            lock (m_lock)
                m_prisms[record.SubAreaId] = prism;

            map.Enter(prism);
            return prism;
        }

        public IReadOnlyList<PrismNpc> All()
        {
            lock (m_lock)
                return m_prisms.Values.ToList();
        }

        public PrismNpc GetPrism(int subAreaId)
        {
            lock (m_lock)
                return m_prisms.TryGetValue(subAreaId, out var prism) ? prism : null;
        }

        public IReadOnlyList<PrismNpc> GetPrisms(Alliance alliance)
        {
            lock (m_lock)
                return m_prisms.Values.Where(x => x.Alliance == alliance).OrderBy(x => x.SubAreaId).ToList();
        }

        static bool IsInsider(Character character, PrismNpc prism) =>
            character.AllianceMember != null && character.AllianceMember.Alliance == prism.Alliance;

        // ---- pose et retrait ------------------------------------------------------------------------

        public PrismPlaceResult Place(Alliance alliance, Map map, short cellId, out PrismNpc prism)
        {
            prism = null;

            if (alliance == null)
                return PrismPlaceResult.NoAlliance;

            if (map?.SubArea == null || cellId < 0 || cellId >= map.Cells.Length)
                return PrismPlaceResult.NoSubArea;

            if (GetPrism(map.SubArea.Id) != null)
                return PrismPlaceResult.SubAreaTaken;

            var record = new AlliancePrismRecord
            {
                AllianceId = alliance.Id,
                SubAreaId = map.SubArea.Id,
                MapId = map.Id,
                CellId = cellId,
                Direction = (int)DirectionsEnum.DIRECTION_SOUTH_EAST,
                State = PrismState.Normal,
                PlacementDate = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                IsNew = true,
            };

            prism = Spawn(record, alliance, map);
            Broadcast(prism, false);
            return PrismPlaceResult.Ok;
        }

        public bool Remove(int subAreaId)
        {
            PrismNpc prism;
            lock (m_lock)
            {
                if (!m_prisms.TryGetValue(subAreaId, out prism))
                    return false;

                m_prisms.Remove(subAreaId);
                if (!prism.Record.IsNew)
                    m_deleted.Add(prism.Record);
            }

            prism.Map.Leave(prism);
            World.Instance.ForEachCharacter(character =>
                character.Client.Send(new PrismRemoveMessage(prism.GetGeolocalized(IsInsider(character, prism)))));
            return true;
        }

        /// <summary>L'alliance disparait : ses prismes aussi.</summary>
        public void RemoveAllOf(Alliance alliance)
        {
            foreach (var prism in GetPrisms(alliance))
                Remove(prism.SubAreaId);
        }

        public bool SetState(int subAreaId, sbyte state, int minutes = 0)
        {
            var prism = GetPrism(subAreaId);
            if (prism == null)
                return false;

            prism.SetState(state, minutes > 0 ? DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeSeconds() : 0);
            Broadcast(prism, true);
            return true;
        }

        // ---- combat ---------------------------------------------------------------------------------

        /// <summary>Monstre « Prisme d'alliance » (monsters_templates 3451) qui represente le prisme dans le combat.</summary>
        public const int PrismMonsterId = 3451;

        /// <summary>Niveau minimal pour attaquer un prisme (ui.prism.errorLevel).</summary>
        public const int MinAttackLevel = 50;

        /// <summary>Duree de la phase de vulnerabilite apres deux attaques reussies.</summary>
        public const int VulnerableMinutes = 120;

        /// <summary>
        /// PrismAttackRequest : l'attaquant lance un combat contre le prisme de sa carte (etats normal ou affaibli).
        /// <paramref name="force"/> (commande MJ de test) ignore alliance, niveau et etat.
        /// </summary>
        public PrismAttackError Attack(Character character, out FightPvPr fight, bool force = false)
        {
            fight = null;
            var prism = character.Map?.SubArea != null ? GetPrism(character.Map.SubArea.Id) : null;

            if (prism == null || prism.Map != character.Map)
                return PrismAttackError.NoPrism;
            if (!force)
            {
                if (character.AllianceMember == null)
                    return PrismAttackError.NoAlliance;
                if (character.AllianceMember.Alliance == prism.Alliance)
                    return PrismAttackError.OwnPrism;
                if (character.Level < MinAttackLevel)
                    return PrismAttackError.Level;
                if (prism.State != PrismState.Normal && prism.State != PrismState.Weakened)
                    return PrismAttackError.State;
            }

            if (prism.Fight != null)
                return PrismAttackError.AlreadyFighting;
            if (character.IsBusy() || character.IsInFight() || !character.IsInWorld)
                return PrismAttackError.Busy;

            var grade = Singleton<MonsterManager>.Instance.GetMonsterGrade(PrismMonsterId, 1);
            if (grade == null)
                return PrismAttackError.NoPrism;

            fight = Singleton<FightManager>.Instance.CreatePvPrFight(character.Map);
            fight.Prism = prism;
            prism.Fight = fight;

            var monster = new Monster(grade, new MonsterGroup(0, prism.Position));
            fight.DefendersTeam.AddFighter(new MonsterFighter(fight.DefendersTeam, monster));
            NotifyStarted(fight);
            fight.ChallengersTeam.AddFighter(character.CreateFighter(fight.ChallengersTeam));
            fight.StartPlacement();

            // l'alliance du prisme est prevenue
            prism.Alliance.Clients.Send(new PrismAttackedMessage(prism.GetGeolocalized(true)));
            return PrismAttackError.Ok;
        }

        public void ReleaseFight(PrismNpc prism, FightPvPr fight)
        {
            if (prism.Fight == fight)
                prism.Fight = null;
        }

        /// <summary>Fin du combat : l'attaque reussie affaiblit le prisme, puis le rend vulnerable.</summary>
        public void OnFightEnded(PrismNpc prism, FightPlayerTeam attackers, bool attackersWon)
        {
            if (attackersWon)
            {
                if (prism.State == PrismState.Normal)
                    SetState(prism.SubAreaId, PrismState.Weakened);
                else if (prism.State == PrismState.Weakened)
                    SetState(prism.SubAreaId, PrismState.Vulnerable, VulnerableMinutes);
            }

            var result = (byte)(attackersWon ? 1 : 0);
            var targets = prism.Alliance.OnlineMembers.Select(x => x.Character).ToList();
            foreach (var character in attackers.Fighters.OfType<CharacterFighter>().Select(x => x.Character))
                if (!targets.Contains(character))
                    targets.Add(character);

            foreach (var character in targets)
                character.Client.Send(new PrismAttackResultMessage(prism.GetGeolocalized(IsInsider(character, prism)), result));

            if (prism.Fight != null)
                SendToListeners(prism.Alliance, new AllianceFightFinishedMessage(FightInfo(prism.Fight)));
        }

        // ---- onglet Combats de l'alliance -------------------------------------------------------------

        readonly HashSet<Character> m_fightListeners = new HashSet<Character>();

        static SocialFightInfo FightInfo(FightPvPr fight) => new SocialFightInfo((short)fight.Id, 1, fight.Map.Id);

        static FightPhase PhaseOf(FightPvPr fight, byte phase) => new FightPhase(phase, phase == 1 ? fight.PlacementEndTimestamp : 0);

        /// <summary>Le prisme dans la liste des defenseurs : le client l'affiche sous le nom « 3451 » (monstre) avec le squelette du prisme.</summary>
        static CharacterMinimalPlusLookInformations PrismEntry(PrismNpc prism) =>
            new CharacterMinimalPlusLookInformations((ulong)prism.Id, PrismMonsterId.ToString(), (ushort)MinAttackLevel, prism.Look.GetEntityLook(), -9);

        void SendToListeners(Alliance alliance, Message message)
        {
            Character[] targets;
            lock (m_lock)
                targets = m_fightListeners.Where(x => x.IsInWorld && x.AllianceMember?.Alliance == alliance).ToArray();

            foreach (var character in targets)
                character.Client.Send(message);
        }

        SocialFight SocialFightOf(FightPvPr fight) => new SocialFight(FightInfo(fight),
            fight.ChallengersTeam.Fighters.OfType<CharacterFighter>().Select(x => x.Character.GetCharacterMinimalPlusLookInformations()).ToArray(),
            new[] { PrismEntry(fight.Prism) }.Concat(fight.DefendersTeam.Fighters.OfType<CharacterFighter>().Select(x => x.Character.GetCharacterMinimalPlusLookInformations())).ToArray(),
            PhaseOf(fight, (byte)(fight.IsStarted ? 0 : 1)));

        /// <summary>StartListenAllianceFight : liste des combats de prisme de l'alliance du joueur.</summary>
        public void StartListening(Character character)
        {
            lock (m_lock)
                m_fightListeners.Add(character);

            var alliance = character.AllianceMember?.Alliance;
            var fights = All().Where(x => x.Fight != null && x.Alliance == alliance).Select(x => SocialFightOf(x.Fight)).ToArray();
            character.Client.Send(new AllianceFightInfoMessage(fights));
        }

        public void StopListening(Character character)
        {
            lock (m_lock)
                m_fightListeners.Remove(character);
        }

        void NotifyStarted(FightPvPr fight)
        {
            SendToListeners(fight.Prism.Alliance, new AllianceFightStartedMessage(FightInfo(fight), PhaseOf(fight, 1)));
            SendToListeners(fight.Prism.Alliance, new AllianceFightFighterAddedMessage(FightInfo(fight), PrismEntry(fight.Prism), (byte)TeamEnum.TEAM_DEFENDER));
        }

        public void NotifyPhase(FightPvPr fight, byte phase) =>
            SendToListeners(fight.Prism.Alliance, new AllianceFightPhaseUpdateMessage(FightInfo(fight), PhaseOf(fight, phase)));

        public void NotifyFighterAdded(FightPvPr fight, CharacterFighter fighter, bool defender) =>
            SendToListeners(fight.Prism.Alliance, new AllianceFightFighterAddedMessage(FightInfo(fight),
                fighter.Character.GetCharacterMinimalPlusLookInformations(), (byte)(defender ? TeamEnum.TEAM_DEFENDER : TeamEnum.TEAM_CHALLENGER)));

        public void NotifyFighterRemoved(FightPvPr fight, CharacterFighter fighter) =>
            SendToListeners(fight.Prism.Alliance, new AllianceFightFighterRemovedMessage(FightInfo(fight), (uint)fighter.Character.Id));

        PrismNpc PrismOfFight(SocialFightInfo info) =>
            All().FirstOrDefault(x => x.Fight != null && x.Fight.Id == info.FightId && x.Map.Id == info.MapId);

        /// <summary>SocialFightJoinRequest : un membre de l'alliance rejoint les defenseurs pendant le placement.</summary>
        public FighterRefusedReasonEnum JoinDefense(Character character, SocialFightInfo info)
        {
            var prism = PrismOfFight(info);
            var fight = prism?.Fight;
            if (fight == null || fight.State != FightState.Placement)
                return FighterRefusedReasonEnum.TOO_LATE;
            if (character.IsBusy() || character.IsInFight() || !character.IsInWorld)
                return FighterRefusedReasonEnum.IM_OCCUPIED;

            var refused = fight.DefendersTeam.CanJoin(character);
            if (refused != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                return refused;

            var origin = character.Map;
            var cell = fight.Map.Cells[prism.Position.Cell.Id];
            character.Area.ExecuteInContext(() =>
            {
                character.Teleport(fight.Map, cell);
                fight.Map.Area.ExecuteInContext(() =>
                {
                    var fighter = character.CreateFighter(fight.DefendersTeam);
                    fight.RememberOrigin(fighter, origin);
                    fight.DefendersTeam.AddFighter(fighter);
                });
            });

            return FighterRefusedReasonEnum.FIGHTER_ACCEPTED;
        }

        /// <summary>SocialFightLeaveRequest : un defenseur quitte le combat tant qu'il est en placement.</summary>
        public void LeaveDefense(Character character, SocialFightInfo info)
        {
            var fight = PrismOfFight(info)?.Fight;
            if (fight == null || fight.State != FightState.Placement || !(character.Fighter?.Team is FightPrismDefenderTeam))
                return;

            fight.DefendersTeam.RemoveFighter(character.Fighter);
        }

        // ---- reseau ---------------------------------------------------------------------------------

        void Broadcast(PrismNpc prism, bool refreshMapActor)
        {
            World.Instance.ForEachCharacter(character =>
                character.Client.Send(new PrismAddOrUpdateMessage(prism.GetGeolocalized(IsInsider(character, prism)))));

            if (refreshMapActor)
                prism.Map.Refresh(prism);
        }

        /// <summary>Liste complete des prismes : a la connexion et quand l'appartenance a une alliance change.</summary>
        public void SendPrisms(Character character)
        {
            var prisms = All();
            character.Client.Send(new PrismsListMessage(prisms.Select(x => x.GetGeolocalized(IsInsider(character, x))).ToArray()));
        }

        // ---- sauvegarde -----------------------------------------------------------------------------

        public void Save()
        {
            List<AlliancePrismRecord> deleted;
            List<AlliancePrismRecord> toWrite;
            lock (m_lock)
            {
                deleted = m_deleted.ToList();
                m_deleted.Clear();
                toWrite = m_prisms.Values.Select(x => x.Record).Where(x => x.IsNew || x.IsDirty).ToList();
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                foreach (var record in deleted.Where(x => x.Id > 0))
                    Database.Execute("DELETE FROM alliance_prisms WHERE Id=@0", record.Id);

                foreach (var record in toWrite)
                {
                    if (record.IsNew)
                    {
                        // une pose recente peut rencontrer la ligne d'un ancien prisme de la meme sous-zone
                        Database.Execute("DELETE FROM alliance_prisms WHERE SubAreaId=@0", record.SubAreaId);
                        Database.Insert(record);
                        record.IsNew = false;
                    }
                    else
                        Database.Update(record);

                    record.IsDirty = false;
                }
            });
        }
    }
}

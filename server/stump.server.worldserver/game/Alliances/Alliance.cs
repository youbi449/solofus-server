using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Alliances;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Game.Alliances
{
    /// <summary>
    /// Une alliance 2.73 : des joueurs (et non des guildes) répartis en rangs, un message du jour, un bulletin,
    /// une fiche de recrutement et des candidatures.
    /// </summary>
    public class Alliance
    {
        public const int MaxMotdLength = 255;
        public const int MaxBulletinLength = 512;

        readonly List<AllianceMember> m_members = new List<AllianceMember>();
        readonly List<AllianceRank> m_ranks = new List<AllianceRank>();
        readonly List<AllianceRankRecord> m_deletedRanks = new List<AllianceRankRecord>();
        readonly HashSet<int> m_applicationListeners = new HashSet<int>();

        public Alliance(AllianceRecord record, IEnumerable<AllianceMemberRecord> members, IEnumerable<AllianceRankRecord> ranks, AllianceRecruitmentRecord recruitment)
        {
            Record = record;
            RecruitmentRecord = recruitment;
            m_members.AddRange(members.Select(x => new AllianceMember(x, this)));

            if (ranks != null)
                m_ranks.AddRange(ranks.Select(x => new AllianceRank(x)));

            if (m_ranks.Count == 0)
                m_ranks.AddRange(AllianceRank.CreateDefaults(record.Id).Select(x => new AllianceRank(x)));
        }

        public AllianceRecord Record { get; }

        public AllianceRecruitmentRecord RecruitmentRecord { get; private set; }

        public int Id => Record.Id;

        public string Name => Record.Name;

        public string Tag => Record.Tag;

        public IReadOnlyList<AllianceMember> Members => m_members;

        public IReadOnlyList<AllianceRank> Ranks => m_ranks;

        public AllianceRank DefaultRank => m_ranks.First(x => x.IsDefault);

        public AllianceMember Boss => m_members.FirstOrDefault(x => x.IsBoss);

        public IEnumerable<AllianceMember> OnlineMembers => m_members.Where(x => x.IsConnected).ToList();

        public bool IsDirty =>
            Record.IsNew || Record.IsDirty || m_members.Any(x => x.Record.IsNew || x.Record.IsDirty) ||
            m_ranks.Any(x => x.Record.IsNew || x.Record.IsDirty) || m_deletedRanks.Count > 0 ||
            (RecruitmentRecord != null && (RecruitmentRecord.IsNew || RecruitmentRecord.IsDirty));

        public SocialEmblem Emblem => new SocialEmblem
        {
            SymbolShape = (short)Record.SymbolShape,
            SymbolColor = Record.SymbolColor,
            BackgroundShape = (byte)Record.BackgroundShape,
            BackgroundColor = Record.BackgroundColor,
        };

        public AllianceRank GetRank(int id) => m_ranks.FirstOrDefault(x => x.Id == id);

        public AllianceMember GetMember(int characterId) => m_members.FirstOrDefault(x => x.Id == characterId);

        public bool CanAddMember() => m_members.Count < 200;

        public Stump.Server.WorldServer.Core.Network.WorldClientCollection Clients =>
            new Stump.Server.WorldServer.Core.Network.WorldClientCollection(OnlineMembers.Select(x => x.Character.Client));

        public void Send(Message message)
        {
            foreach (var member in OnlineMembers)
                member.Character.Client.Send(message);
        }

        // ---- informations réseau --------------------------------------------------------------------

        public AllianceInformation GetInformation() => new AllianceInformation(Emblem)
        {
            AllianceId = (uint)Id,
            AllianceTag = Tag,
            AllianceName = Name,
        };

        public BasicNamedAllianceInformations GetNamedInformation() => new BasicNamedAllianceInformations
        {
            AllianceId = (uint)Id,
            AllianceTag = Tag,
            AllianceName = Name,
        };

        public AllianceFactSheetInformation GetFactSheet() => new AllianceFactSheetInformation(Record.CreationDate, (short)m_members.Count, 0, 0, GetRecruitmentInformation())
        {
            AllianceId = (uint)Id,
            AllianceTag = Tag,
            AllianceName = Name,
            AllianceEmblem = Emblem,
        };

        public AllianceRecruitmentInformation GetRecruitmentInformation()
        {
            var record = RecruitmentRecord;

            return new AllianceRecruitmentInformation
            {
                SocialId = Id,
                RecruitmentType = record?.RecruitmentType ?? (byte)0,
                RecruitmentTitle = record?.Title ?? "",
                RecruitmentText = record?.Text ?? "",
                SelectedLanguages = GuildRecruitmentIds.Parse(record?.Languages),
                SelectedCriterion = GuildRecruitmentIds.Parse(record?.Criteria),
                MinLevel = record?.MinLevel ?? (short)0,
                MinLevelFacultative = record?.MinLevelFacultative ?? false,
                InvalidatedByModeration = false,
                LastEditPlayerName = record?.LastEditPlayerName ?? "",
                LastEditDate = record?.LastEditDate ?? 0,
                RecruitmentAutoLocked = false,
            };
        }

        public AllianceInsiderInfoMessage GetInsiderInfo() => new AllianceInsiderInfoMessage(GetFactSheet(),
            m_members.Select(x => x.GetNetworkMember()).ToArray(),
            Prisms.PrismManager.Instance.GetPrisms(this).Select(x => x.GetGeolocalized(true)).ToArray(), new TaxCollectorInformations[0]);

        public AllianceFactsMessage GetFacts()
        {
            var boss = Boss;

            return new AllianceFactsMessage(GetFactSheet(),
                m_members.Select(x => new CharacterMinimalSocialPublicInformations
                {
                    ObjectId = (ulong)x.Id,
                    Name = x.Name,
                    Level = (ushort)(x.IsConnected ? x.Character.Level : x.Record.Level),
                    Rank = x.Rank.GetPublicInformation(),
                }).ToArray(),
                new ushort[0], (ulong)(boss?.Id ?? 0), boss?.Name ?? "");
        }

        // ---- envois à un client ---------------------------------------------------------------------

        /// <summary>État complet d'un membre qui se connecte ou ouvre l'onglet : rangs d'abord, puis appartenance (le rang doit exister côté client).</summary>
        public void SendState(AllianceMember member)
        {
            var client = member.Character?.Client;
            if (client == null)
                return; // le joueur se deconnecte pendant la demande

            client.Send(new AllianceRanksMessage(m_ranks.Select(x => x.GetNetworkRank()).ToArray()));
            client.Send(new AllianceRecruitmentInformationMessage(GetRecruitmentInformation()));
            client.Send(new AllianceMembershipMessage { AllianceInfo = GetInformation(), RankId = (uint)member.RankId });

            if (!string.IsNullOrEmpty(Record.Motd))
                client.Send(new AllianceMotdMessage(Record.Motd, Record.MotdDate, (ulong)Record.MotdAuthorId, Record.MotdAuthorName ?? ""));

            if (!string.IsNullOrEmpty(Record.Bulletin))
                client.Send(new AllianceBulletinMessage { Content = Record.Bulletin, Timestamp = Record.BulletinDate, MemberId = (ulong)Record.BulletinAuthorId, MemberName = Record.BulletinAuthorName ?? "" });
        }

        public void SendRanks() => Send(new AllianceRanksMessage(m_ranks.Select(x => x.GetNetworkRank()).ToArray()));

        public void UpdateMember(AllianceMember member) => Send(new AllianceMemberInformationUpdateMessage(member.GetNetworkMember()));

        // ---- membres ---------------------------------------------------------------------------------

        /// <summary>Ajoute un joueur connecté ; le premier membre est le général.</summary>
        public bool AddMember(Character character, bool asBoss = false)
        {
            if (!CanAddMember() || character.AllianceMember != null)
                return false;

            var record = new AllianceMemberRecord
            {
                CharacterId = character.Id,
                AllianceId = Id,
                RankId = asBoss || m_members.Count == 0 ? AllianceRank.BossRankId : AllianceRank.DefaultRankId,
                EnrollmentDate = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IsNew = true,
                IsDirty = true,
            };

            var member = new AllianceMember(record, this) { Character = character };
            member.Snapshot(character);
            m_members.Add(member);
            character.AllianceMember = member;
            AllianceManager.Instance.RegisterMember(member);

            character.Client.Send(new AllianceRanksMessage(m_ranks.Select(x => x.GetNetworkRank()).ToArray()));
            character.Client.Send(new AllianceRecruitmentInformationMessage(GetRecruitmentInformation()));
            character.Client.Send(new AllianceJoinedMessage(GetInformation(), (uint)member.RankId));

            if (!string.IsNullOrEmpty(Record.Motd))
                character.Client.Send(new AllianceMotdMessage(Record.Motd, Record.MotdDate, (ulong)Record.MotdAuthorId, Record.MotdAuthorName ?? ""));

            UpdateMember(member);
            Prisms.PrismManager.Instance.SendPrisms(character);
            character.RefreshActor();
            return true;
        }

        /// <summary>Retire un membre (départ ou exclusion). Le général ne part pas tant que d'autres membres restent.</summary>
        public bool RemoveMember(AllianceMember member, bool kicked)
        {
            if (member == null || !m_members.Contains(member) || (member.IsBoss && m_members.Count > 1))
                return false;

            var leaving = new AllianceMemberLeavingMessage(kicked, member.Id);
            Send(leaving);

            m_members.Remove(member);
            AllianceManager.Instance.UnregisterMember(member);

            var character = member.Character;
            if (character != null)
            {
                character.AllianceMember = null;
                character.Client.Send(new AllianceLeftMessage());
                Prisms.PrismManager.Instance.SendPrisms(character);
                character.RefreshActor();
            }

            m_applicationListeners.Remove(member.Id);

            if (m_members.Count == 0)
                AllianceManager.Instance.DeleteAlliance(this);

            return true;
        }

        public void OnCharacterConnected(AllianceMember member, Character character)
        {
            member.Character = character;
            member.Snapshot(character);
            UpdateMember(member);
        }

        public void OnCharacterDisconnected(AllianceMember member)
        {
            var character = member.Character;
            if (character != null)
                member.Snapshot(character);

            member.Character = null;
            m_applicationListeners.Remove(member.Id);
            UpdateMember(member);
        }

        public bool ChangeMemberRank(AllianceMember actor, int memberId, int rankId)
        {
            var target = GetMember(memberId);
            var rank = GetRank(rankId);

            if (actor == null || target == null || rank == null || !actor.HasRight(AllianceRank.RightAssignRanks) || rank.IsBoss)
                return false;

            // on ne touche qu'aux membres et aux rangs situés sous le sien (le général : tous les membres, sauf lui-même)
            if (!actor.IsBoss && (target.Rank.Order <= actor.Rank.Order || rank.Order <= actor.Rank.Order))
                return false;

            if (target.IsBoss)
                return false;

            target.RankId = rank.Id;
            UpdateMember(target);
            return true;
        }

        public bool Kick(AllianceMember actor, int memberId)
        {
            var target = GetMember(memberId);
            if (actor == null || target == null)
                return false;

            // départ volontaire
            if (target == actor)
                return RemoveMember(target, false);

            if (!actor.HasRight(AllianceRank.RightKick) || target.IsBoss || (!actor.IsBoss && target.Rank.Order <= actor.Rank.Order))
                return false;

            return RemoveMember(target, true);
        }

        // ---- message du jour, bulletin ---------------------------------------------------------------

        static int NowSeconds() => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// <summary>Renvoie 0 si accepté, sinon la raison (SocialNoticeErrorEnum).</summary>
        public sbyte SetMotd(AllianceMember actor, string content)
        {
            content = (content ?? "").Trim();
            if (actor == null || !actor.HasRight(AllianceRank.RightEditMotd))
                return 1;

            if (content.Length > MaxMotdLength)
                return 0;

            Record.Motd = content;
            Record.MotdDate = NowSeconds();
            Record.MotdAuthorId = actor.Id;
            Record.MotdAuthorName = actor.Name;
            Record.IsDirty = true;
            Send(new AllianceMotdMessage(content, Record.MotdDate, (ulong)actor.Id, actor.Name));
            return -1;
        }

        public sbyte SetBulletin(AllianceMember actor, string content)
        {
            content = (content ?? "").Trim();
            if (actor == null || !actor.HasRight(AllianceRank.RightEditBulletin))
                return 1;

            if (content.Length > MaxBulletinLength)
                return 0;

            Record.Bulletin = content;
            Record.BulletinDate = NowSeconds();
            Record.BulletinAuthorId = actor.Id;
            Record.BulletinAuthorName = actor.Name;
            Record.IsDirty = true;
            Send(new AllianceBulletinMessage { Content = content, Timestamp = Record.BulletinDate, MemberId = (ulong)actor.Id, MemberName = actor.Name });
            return -1;
        }

        // ---- nom, tag, emblème -----------------------------------------------------------------------

        public void Rename(string name, string tag)
        {
            Record.Name = name;
            Record.Tag = tag;
            Record.IsDirty = true;
            RefreshActors();
        }

        public void SetEmblem(SocialEmblem emblem)
        {
            Record.SymbolShape = emblem.SymbolShape;
            Record.SymbolColor = emblem.SymbolColor;
            Record.BackgroundShape = emblem.BackgroundShape;
            Record.BackgroundColor = emblem.BackgroundColor;
            Record.IsDirty = true;
            RefreshActors();
        }

        void RefreshActors()
        {
            foreach (var member in OnlineMembers)
            {
                member.Character.Client.Send(new AllianceMembershipMessage { AllianceInfo = GetInformation(), RankId = (uint)member.RankId });
                member.Character.RefreshActor();
            }
        }

        // ---- recrutement et candidatures --------------------------------------------------------------

        public bool UpdateRecruitment(AllianceMember actor, AllianceRecruitmentInformation info)
        {
            if (actor == null || info == null || !actor.HasRight(AllianceRank.RightManageRecruitment))
                return false;

            var title = (info.RecruitmentTitle ?? "").Trim();
            var text = (info.RecruitmentText ?? "").Trim();
            if (title.Length > 64 || text.Length > 512 || info.RecruitmentType > 2)
                return false;

            var record = RecruitmentRecord ?? new AllianceRecruitmentRecord { AllianceId = Id, IsNew = true };
            record.RecruitmentType = info.RecruitmentType;
            record.Title = title;
            record.Text = text;
            record.Languages = GuildRecruitmentIds.Join(info.SelectedLanguages);
            record.Criteria = GuildRecruitmentIds.Join(info.SelectedCriterion);
            record.MinLevel = info.MinLevel;
            record.MinLevelFacultative = info.MinLevelFacultative;
            record.LastEditPlayerName = actor.Name;
            record.LastEditDate = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            record.IsDirty = true;
            RecruitmentRecord = record;

            Send(new AllianceRecruitmentInformationMessage(GetRecruitmentInformation()));
            return true;
        }

        IEnumerable<AllianceMember> ApplicationManagers() => m_members.Where(x => x.IsConnected && x.HasRight(AllianceRank.RightManageApplications)).ToList();

        public void SetApplicationListening(AllianceMember member, bool listen)
        {
            lock (m_applicationListeners)
            {
                if (listen && member.HasRight(AllianceRank.RightManageApplications))
                    m_applicationListeners.Add(member.Id);
                else
                    m_applicationListeners.Remove(member.Id);
            }
        }

        public void NotifyApplication(AllianceApplicationRecord record, SocialApplicationStateEnum state)
        {
            var apply = AllianceManager.ToNetwork(record);
            List<int> listeners;
            lock (m_applicationListeners)
                listeners = m_applicationListeners.ToList();

            foreach (var member in ApplicationManagers())
            {
                if (state == SocialApplicationStateEnum.Added)
                    member.Character.Client.Send(new AllianceApplicationReceivedMessage(record.PlayerName, record.PlayerId));

                if (listeners.Contains(member.Id))
                    member.Character.Client.Send(new AllianceListApplicationModifiedMessage(apply, (byte)state, record.PlayerId));
            }
        }

        /// <summary>Accepte (ou refuse) une candidature d'un joueur connecté. Un candidat hors ligne ne peut pas être accepté.</summary>
        public bool AnswerApplication(AllianceMember actor, int playerId, bool accepted)
        {
            var application = AllianceManager.Instance.GetApplication(playerId);

            if (actor == null || !actor.HasRight(AllianceRank.RightManageApplications) || application == null || application.AllianceId != Id)
                return false;

            var applicant = World.Instance.GetCharacter(playerId);
            var joined = accepted && applicant != null && applicant.AllianceMember == null && AddMember(applicant);

            AllianceManager.Instance.RemoveApplication(playerId);
            NotifyApplication(application, SocialApplicationStateEnum.Deleted);
            applicant?.Client.Send(new AllianceApplicationIsAnsweredMessage(joined, GetInformation()));
            return !accepted || joined;
        }

        // ---- rangs -------------------------------------------------------------------------------------

        static void RenumberRanks(IEnumerable<AllianceRank> ordered)
        {
            var order = 0;
            foreach (var rank in ordered.ToList())
                rank.SetOrder(order++);
        }

        static bool IsValidRankName(string name) => name != null && name.Length >= AllianceRank.MinNameLength && name.Length <= AllianceRank.MaxNameLength;

        static bool CanManageRank(AllianceMember actor, AllianceRank target)
        {
            if (actor == null || !actor.HasRight(AllianceRank.RightManageRanks) || target == null || !target.Modifiable)
                return false;

            return actor.IsBoss || target.Order > actor.Rank.Order;
        }

        public bool CreateRank(AllianceMember actor, int parentRankId, int gfxId, string name)
        {
            name = (name ?? "").Trim();
            var parent = GetRank(parentRankId);

            if (actor == null || !actor.HasRight(AllianceRank.RightManageRanks) || parent == null || !IsValidRankName(name) || m_ranks.Count >= AllianceRank.MaxRanks)
                return false;

            var actorRights = actor.Rank.Rights;
            var rights = parent.Rights.Where(actorRights.Contains).ToArray();

            var last = DefaultRank;
            var rank = new AllianceRank(AllianceRank.NewRecord(Id, m_ranks.Max(x => x.Id) + 1, name, last.Order, gfxId, true, rights));

            var ordered = m_ranks.OrderBy(x => x.Order).ToList();
            ordered.Insert(ordered.IndexOf(last), rank);
            m_ranks.Add(rank);
            RenumberRanks(ordered);

            SendRanks();
            return true;
        }

        public bool UpdateRank(AllianceMember actor, int rankId, string name, int gfxId)
        {
            name = (name ?? "").Trim();
            var rank = GetRank(rankId);

            if (!CanManageRank(actor, rank) || !IsValidRankName(name))
                return false;

            rank.Update(name, gfxId);
            SendRanks();
            return true;
        }

        public bool UpdateRankRights(AllianceMember actor, int rankId, int[] rights)
        {
            var rank = GetRank(rankId);

            if (!CanManageRank(actor, rank))
                return false;

            var actorRights = actor.Rank.Rights;
            var kept = rank.Rights.Where(x => !actorRights.Contains(x));
            var granted = (rights ?? new int[0]).Where(actorRights.Contains);
            rank.SetRights(kept.Concat(granted));

            SendRanks();
            return true;
        }

        public bool ReorderRanks(AllianceMember actor, IEnumerable<RankInformation> received)
        {
            if (actor == null || !actor.HasRight(AllianceRank.RightManageRanks))
                return false;

            var old = m_ranks.OrderBy(x => x.Order).ToList();
            var sequence = received.Where(x => GetRank(x.ObjectId) != null).OrderBy(x => x.Order).Select(x => GetRank(x.ObjectId)).Distinct().ToList();

            var middle = sequence.Where(x => !x.IsBoss && !x.IsDefault).ToList();
            middle.AddRange(old.Where(x => !x.IsBoss && !x.IsDefault && !middle.Contains(x)));

            var result = new List<AllianceRank>();
            result.AddRange(old.Where(x => x.IsBoss));
            result.AddRange(middle);
            result.AddRange(old.Where(x => x.IsDefault && !x.IsBoss));

            var allowed = result.Count == old.Count &&
                old.Where(x => !x.Modifiable || (!actor.IsBoss && x.Order <= actor.Rank.Order)).All(x => old.IndexOf(x) == result.IndexOf(x));

            if (allowed)
                RenumberRanks(result);

            SendRanks();
            return allowed;
        }

        public bool RemoveRank(AllianceMember actor, int rankId, int newRankId)
        {
            var rank = GetRank(rankId);
            var replacement = GetRank(newRankId);

            if (!CanManageRank(actor, rank) || replacement == null || replacement == rank)
                return false;

            if (replacement.IsBoss || (!actor.IsBoss && replacement.Order <= actor.Rank.Order))
                return false;

            var moved = m_members.Where(x => x.RankId == rank.Id).ToList();
            foreach (var member in moved)
                member.RankId = replacement.Id;

            m_ranks.Remove(rank);
            if (!rank.Record.IsNew)
                m_deletedRanks.Add(rank.Record);

            RenumberRanks(m_ranks.OrderBy(x => x.Order));

            SendRanks();
            foreach (var member in moved)
                UpdateMember(member);

            return true;
        }

        // ---- persistance -------------------------------------------------------------------------------

        public void Save(ORM.Database database)
        {
            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                if (Record.IsNew)
                    database.Insert(Record);
                else if (Record.IsDirty)
                    database.Update(Record);

                Record.IsNew = false;
                Record.IsDirty = false;

                foreach (var member in m_members.ToList().Where(x => x.Record.IsNew || x.Record.IsDirty))
                {
                    member.Record.AllianceId = Id;

                    if (member.Record.IsNew)
                        database.Insert(member.Record);
                    else
                        database.Update(member.Record);

                    member.Record.IsNew = false;
                    member.Record.IsDirty = false;
                }

                foreach (var rank in m_ranks.ToList().Where(x => x.Record.IsNew || x.Record.IsDirty))
                {
                    rank.Record.AllianceId = Id;

                    if (rank.Record.IsNew)
                        database.Insert(rank.Record);
                    else
                        database.Update(rank.Record);

                    rank.Record.IsNew = false;
                    rank.Record.IsDirty = false;
                }

                var recruitment = RecruitmentRecord;
                if (recruitment != null && (recruitment.IsNew || recruitment.IsDirty))
                {
                    if (recruitment.IsNew)
                        database.Insert(recruitment);
                    else
                        database.Update(recruitment);

                    recruitment.IsNew = false;
                    recruitment.IsDirty = false;
                }

                foreach (var deleted in m_deletedRanks.ToList())
                {
                    database.Execute("DELETE FROM alliance_ranks WHERE AllianceId=@0 AND RankId=@1", Id, deleted.RankId);
                    m_deletedRanks.Remove(deleted);
                }
            });
        }
    }

    /// <summary>Listes d'ids séparés par des virgules (langues et critères d'une fiche de recrutement).</summary>
    public static class GuildRecruitmentIds
    {
        public static int[] Parse(string ids)
        {
            if (string.IsNullOrWhiteSpace(ids))
                return new int[0];

            return ids.Split(',').Select(x => int.TryParse(x, out var v) ? v : -1).Where(x => x >= 0).ToArray();
        }

        public static string Join(int[] ids) => string.Join(",", (ids ?? new int[0]).Distinct().OrderBy(x => x));
    }
}

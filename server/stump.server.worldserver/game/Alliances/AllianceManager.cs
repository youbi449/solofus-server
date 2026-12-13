using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database;
using Stump.Server.WorldServer.Database.Alliances;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Game.Alliances
{
    /// <summary>Résultats de création / modification d'une alliance (SocialGroupOperationResultEnum du client 2.73).</summary>
    public static class AllianceResult
    {
        public const sbyte Ok = 1;
        public const sbyte NameInvalid = 2;
        public const sbyte AlreadyInGroup = 3;
        public const sbyte NameAlreadyExists = 4;
        public const sbyte RequirementUnmet = 7;
        public const sbyte EmblemInvalid = 8;
        public const sbyte TagInvalid = 9;
        public const sbyte TagAlreadyExists = 10;
        public const sbyte Unknown = 99;
    }

    public class AllianceManager : DataManager<AllianceManager>, ISaveable
    {
        public const int MaxApplyTextLength = 255;

        static readonly Regex NameRegex = new Regex("^[a-zA-Z0-9' -]{3,30}$", RegexOptions.Compiled);
        static readonly Regex TagRegex = new Regex("^[a-zA-Z]{3,5}$", RegexOptions.Compiled);

        readonly object m_lock = new object();
        readonly Dictionary<int, Alliance> m_alliances = new Dictionary<int, Alliance>();
        readonly Dictionary<int, AllianceMember> m_members = new Dictionary<int, AllianceMember>();
        readonly Dictionary<int, AllianceApplicationRecord> m_applications = new Dictionary<int, AllianceApplicationRecord>();
        readonly Dictionary<int, int> m_invitations = new Dictionary<int, int>(); // invité -> inviteur
        readonly Dictionary<int, DateTime> m_invitationDates = new Dictionary<int, DateTime>(); // invité -> émission (une invitation sans réponse expire)
        static readonly TimeSpan InvitationLifetime = TimeSpan.FromMinutes(1);
        readonly Stack<Alliance> m_toDelete = new Stack<Alliance>();
        readonly Stack<AllianceMemberRecord> m_membersToDelete = new Stack<AllianceMemberRecord>();

        [Initialization(InitializationPass.Sixth)]
        public override void Initialize()
        {
            var members = Database.Query<AllianceMemberRecord>(AllianceMemberRelator.FetchQuery).GroupBy(x => x.AllianceId).ToDictionary(x => x.Key, x => x.ToList());
            var ranks = Database.Query<AllianceRankRecord>(AllianceRankRelator.FetchQuery).GroupBy(x => x.AllianceId).ToDictionary(x => x.Key, x => x.ToList());
            var recruitments = Database.Query<AllianceRecruitmentRecord>(AllianceRecruitmentRelator.FetchQuery).ToDictionary(x => x.AllianceId);

            foreach (var record in Database.Query<AllianceRecord>(AllianceRelator.FetchQuery))
            {
                var alliance = new Alliance(record,
                    members.TryGetValue(record.Id, out var m) ? m : new List<AllianceMemberRecord>(),
                    ranks.TryGetValue(record.Id, out var r) ? r : null,
                    recruitments.TryGetValue(record.Id, out var c) ? c : null);

                m_alliances[record.Id] = alliance;
                foreach (var member in alliance.Members)
                    m_members[member.Id] = member;
            }

            foreach (var application in Database.Query<AllianceApplicationRecord>(AllianceApplicationRelator.FetchQuery))
                m_applications[application.PlayerId] = application;

            World.Instance.RegisterSaveableInstance(this);
        }

        public Alliance GetAlliance(int id)
        {
            lock (m_lock)
                return m_alliances.TryGetValue(id, out var alliance) ? alliance : null;
        }

        public AllianceMember TryGetMember(int characterId)
        {
            lock (m_lock)
                return m_members.TryGetValue(characterId, out var member) ? member : null;
        }

        public void RegisterMember(AllianceMember member)
        {
            lock (m_lock)
                m_members[member.Id] = member;
        }

        public void UnregisterMember(AllianceMember member)
        {
            lock (m_lock)
                m_members.Remove(member.Id);

            if (!member.Record.IsNew)
                m_membersToDelete.Push(member.Record);
        }

        public bool NameExists(string name)
        {
            lock (m_lock)
                return m_alliances.Values.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public bool TagExists(string tag)
        {
            lock (m_lock)
                return m_alliances.Values.Any(x => string.Equals(x.Tag, tag, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsValidName(string name) => name != null && NameRegex.IsMatch(name) && name.Trim() == name;

        public static bool IsValidTag(string tag) => tag != null && TagRegex.IsMatch(tag);

        static bool IsValidEmblem(SocialEmblem emblem) => emblem != null && emblem.SymbolShape >= 0 && emblem.BackgroundShape >= 0;

        /// <summary>Créer une alliance exige d'être maître d'une guilde et de n'être dans aucune alliance.</summary>
        public sbyte CreateAlliance(Character creator, string name, string tag, SocialEmblem emblem)
        {
            if (creator.AllianceMember != null)
                return AllianceResult.AlreadyInGroup;

            if (creator.GuildMember == null || !creator.GuildMember.IsBoss)
                return AllianceResult.RequirementUnmet;

            name = (name ?? "").Trim();
            tag = (tag ?? "").Trim();

            if (!IsValidName(name))
                return AllianceResult.NameInvalid;

            if (!IsValidTag(tag))
                return AllianceResult.TagInvalid;

            if (!IsValidEmblem(emblem))
                return AllianceResult.EmblemInvalid;

            if (NameExists(name))
                return AllianceResult.NameAlreadyExists;

            if (TagExists(tag))
                return AllianceResult.TagAlreadyExists;

            var record = new AllianceRecord
            {
                Name = name,
                Tag = tag,
                SymbolShape = emblem.SymbolShape,
                SymbolColor = emblem.SymbolColor,
                BackgroundShape = emblem.BackgroundShape,
                BackgroundColor = emblem.BackgroundColor,
                CreationDate = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Motd = "",
                MotdAuthorName = "",
                Bulletin = "",
                BulletinAuthorName = "",
            };

            // l'identifiant vient de la base : on insère tout de suite, le reste est écrit à la sauvegarde
            Database.Insert(record);
            record.IsNew = false;

            var alliance = new Alliance(record, new AllianceMemberRecord[0], null, null);
            lock (m_lock)
                m_alliances[record.Id] = alliance;

            alliance.AddMember(creator, true);
            return AllianceResult.Ok;
        }

        public void DeleteAlliance(Alliance alliance)
        {
            lock (m_lock)
                m_alliances.Remove(alliance.Id);

            RemoveApplicationsOf(alliance.Id);
            Prisms.PrismManager.Instance.RemoveAllOf(alliance);
            m_toDelete.Push(alliance);
        }

        // ---- annuaire ---------------------------------------------------------------------------------

        public IEnumerable<Alliance> All()
        {
            lock (m_lock)
                return m_alliances.Values.ToList();
        }

        // ---- candidatures -----------------------------------------------------------------------------

        public AllianceApplicationRecord GetApplication(int playerId)
        {
            lock (m_lock)
                return m_applications.TryGetValue(playerId, out var record) ? record : null;
        }

        public IReadOnlyList<AllianceApplicationRecord> GetApplications(int allianceId)
        {
            lock (m_lock)
                return m_applications.Values.Where(x => x.AllianceId == allianceId).OrderBy(x => x.CreationDate).ToList();
        }

        public int CountApplications(int allianceId)
        {
            lock (m_lock)
                return m_applications.Values.Count(x => x.AllianceId == allianceId);
        }

        public AllianceApplicationRecord SubmitApplication(Character character, int allianceId, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaxApplyTextLength)
                return null;

            var record = new AllianceApplicationRecord
            {
                AllianceId = allianceId,
                PlayerId = character.Id,
                PlayerName = character.Name,
                Breed = (byte)character.Breed.Id,
                Sex = character.Sex == Stump.DofusProtocol.Enums.SexTypeEnum.SEX_FEMALE,
                Level = character.Level,
                AccountId = character.Account.Id,
                AccountNickname = character.Account.Nickname ?? "",
                ApplyText = text,
                CreationDate = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds,
            };

            lock (m_lock)
                m_applications[record.PlayerId] = record;

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                Database.Execute("DELETE FROM alliance_applications WHERE PlayerId=@0", record.PlayerId);
                Database.Insert(record);
            });

            return record;
        }

        public AllianceApplicationRecord UpdateApplication(int playerId, int allianceId, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaxApplyTextLength)
                return null;

            AllianceApplicationRecord record;
            lock (m_lock)
            {
                if (!m_applications.TryGetValue(playerId, out record))
                    return null;

                record.AllianceId = allianceId;
                record.ApplyText = text;
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("UPDATE alliance_applications SET AllianceId=@0, ApplyText=@1 WHERE PlayerId=@2", allianceId, text, playerId));

            return record;
        }

        public bool RemoveApplication(int playerId)
        {
            lock (m_lock)
            {
                if (!m_applications.Remove(playerId))
                    return false;
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("DELETE FROM alliance_applications WHERE PlayerId=@0", playerId));
            return true;
        }

        void RemoveApplicationsOf(int allianceId)
        {
            lock (m_lock)
            {
                foreach (var id in m_applications.Values.Where(x => x.AllianceId == allianceId).Select(x => x.PlayerId).ToList())
                    m_applications.Remove(id);
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
                Database.Execute("DELETE FROM alliance_applications WHERE AllianceId=@0", allianceId));
        }

        public static SocialApplicationInformation ToNetwork(AllianceApplicationRecord record)
        {
            var online = World.Instance.GetCharacter(record.PlayerId);

            return new SocialApplicationInformation
            {
                PlayerInfo = new ApplicationPlayerInformation
                {
                    PlayerId = record.PlayerId,
                    PlayerName = record.PlayerName,
                    Breed = record.Breed,
                    Sex = record.Sex,
                    Level = online?.Level ?? record.Level,
                    AccountId = record.AccountId,
                    AccountTag = "",
                    AccountNickname = record.AccountNickname,
                    Status = online?.Status ?? new PlayerStatus((sbyte)Stump.DofusProtocol.Enums.PlayerStatusEnum.PLAYER_STATUS_OFFLINE),
                },
                ApplyText = record.ApplyText,
                CreationDate = record.CreationDate,
            };
        }

        // ---- invitations ------------------------------------------------------------------------------

        public void Invite(Character inviter, Character target)
        {
            var member = inviter.AllianceMember;

            if (member == null || target == null || target == inviter || !member.HasRight(AllianceRank.RightManageApplications) ||
                target.AllianceMember != null || !member.Alliance.CanAddMember() || HasPendingInvitation(target.Id))
            {
                inviter.Client.Send(new AllianceInvitationStateRecruterMessage(target?.Name ?? "", 0));
                return;
            }

            lock (m_lock)
            {
                m_invitations[target.Id] = inviter.Id;
                m_invitationDates[target.Id] = DateTime.UtcNow;
            }

            inviter.Client.Send(new AllianceInvitationStateRecruterMessage(target.Name, 1));
            target.Client.Send(new AllianceInvitedMessage((ulong)inviter.Id, inviter.Name, member.Alliance.GetNamedInformation()));
            target.Client.Send(new AllianceInvitationStateRecrutedMessage(1));
        }

        bool HasPendingInvitation(int targetId)
        {
            lock (m_lock)
            {
                if (!m_invitations.ContainsKey(targetId))
                    return false;

                // Invitation jamais traitée (invité déconnecté, client planté) : elle ne doit pas bloquer l'invité pour toujours.
                if (m_invitationDates.TryGetValue(targetId, out DateTime sent) && DateTime.UtcNow - sent > InvitationLifetime)
                {
                    m_invitations.Remove(targetId);
                    m_invitationDates.Remove(targetId);
                    return false;
                }

                return true;
            }
        }

        /// <summary>Réponse de l'invité, ou annulation par l'inviteur (le client envoie alors Accept = false).</summary>
        public void AnswerInvitation(Character answering, bool accept)
        {
            int otherId;
            Character target;
            Character inviter;

            lock (m_lock)
            {
                if (m_invitations.TryGetValue(answering.Id, out otherId))
                {
                    m_invitations.Remove(answering.Id);
                    target = answering;
                    inviter = World.Instance.GetCharacter(otherId);
                }
                else
                {
                    var entry = m_invitations.FirstOrDefault(x => x.Value == answering.Id);
                    if (entry.Value != answering.Id)
                        return;

                    m_invitations.Remove(entry.Key);
                    target = World.Instance.GetCharacter(entry.Key);
                    inviter = answering;
                    accept = false;
                }
            }

            var alliance = inviter?.AllianceMember?.Alliance;
            var joined = accept && alliance != null && target != null && target.AllianceMember == null && alliance.AddMember(target);
            AllianceManager.Instance.RemoveApplication(target?.Id ?? 0);

            var state = joined ? (sbyte)3 : (sbyte)2;
            inviter?.Client.Send(new AllianceInvitationStateRecruterMessage(target?.Name ?? "", state));
            target?.Client.Send(new AllianceInvitationStateRecrutedMessage(state));
        }

        // ---- sauvegarde -------------------------------------------------------------------------------

        public void Save()
        {
            lock (m_lock)
            {
                while (m_toDelete.Count > 0)
                {
                    var alliance = m_toDelete.Pop();
                    var id = alliance.Id;

                    WorldServer.Instance.IOTaskPool.AddMessage(() =>
                    {
                        Database.Execute("DELETE FROM alliance_ranks WHERE AllianceId=@0", id);
                        Database.Execute("DELETE FROM alliance_members WHERE AllianceId=@0", id);
                        Database.Execute("DELETE FROM alliance_recruitment WHERE AllianceId=@0", id);
                        Database.Execute("DELETE FROM alliances WHERE Id=@0", id);
                    });
                }

                while (m_membersToDelete.Count > 0)
                {
                    var record = m_membersToDelete.Pop();
                    var characterId = record.CharacterId;

                    WorldServer.Instance.IOTaskPool.AddMessage(() =>
                        Database.Execute("DELETE FROM alliance_members WHERE CharacterId=@0", characterId));
                }

                // les suppressions passent avant les écritures : un joueur qui revient dans l'alliance garde sa nouvelle ligne
                foreach (var alliance in m_alliances.Values.Where(x => x.IsDirty))
                    alliance.Save(Database);
            }
        }
    }
}

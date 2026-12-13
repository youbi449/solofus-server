using System;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Alliances;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Alliances
{
    /// <summary>Un joueur membre d'une alliance (connecté ou non).</summary>
    public class AllianceMember
    {
        public AllianceMember(AllianceMemberRecord record, Alliance alliance)
        {
            Record = record;
            Alliance = alliance;
        }

        public AllianceMemberRecord Record { get; }

        public Alliance Alliance { get; }

        /// <summary>Personnage connecté, null hors ligne.</summary>
        public Character Character { get; set; }

        public int Id => Record.CharacterId;

        public bool IsConnected => Character != null;

        public string Name => Character != null ? Character.Name : Record.Name;

        public int RankId
        {
            get => Record.RankId;
            set
            {
                Record.RankId = value;
                Record.IsDirty = true;
            }
        }

        public AllianceRank Rank => Alliance.GetRank(RankId) ?? Alliance.DefaultRank;

        public bool IsBoss => RankId == AllianceRank.BossRankId;

        public bool HasRight(int rightId) => Rank.HasRight(rightId);

        /// <summary>Met à jour la photo gardée en base (nom, niveau, classe...) depuis le personnage connecté.</summary>
        public void Snapshot(Character character)
        {
            Record.Name = character.Name;
            Record.Level = character.Level;
            Record.Breed = (byte)character.Breed.Id;
            Record.Sex = character.Sex == SexTypeEnum.SEX_FEMALE;
            Record.AccountId = character.Account.Id;
            Record.LastConnection = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Record.IsDirty = true;
        }

        public AllianceMemberInfo GetNetworkMember()
        {
            var online = Character;
            var hours = online != null
                ? (short)0
                : (short)Math.Min(short.MaxValue, Math.Max(0, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Record.LastConnection) / 3600));

            return new AllianceMemberInfo(0)
            {
                ObjectId = (ulong)Id,
                Name = Name,
                Level = (ushort)(online != null ? online.Level : Record.Level),
                Breed = online != null ? (byte)online.Breed.Id : Record.Breed,
                Sex = online != null ? online.Sex == SexTypeEnum.SEX_FEMALE : Record.Sex,
                Connected = online == null ? (byte)0 : online.IsInFight() ? (byte)2 : (byte)1,
                HoursSinceLastConnection = hours,
                AccountId = Record.AccountId,
                Status = online != null ? online.Status : new PlayerStatus((sbyte)PlayerStatusEnum.PLAYER_STATUS_OFFLINE),
                RankId = RankId,
                EnrollmentDate = Record.EnrollmentDate,
            };
        }
    }
}

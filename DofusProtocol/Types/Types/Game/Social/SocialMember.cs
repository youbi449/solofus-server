namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialMember : CharacterMinimalInformations
    {
        public new const short Id = 9920;
        public override short TypeId
        {
            get { return Id; }
        }
        public byte Breed { get; set; }
        public bool Sex { get; set; }
        public byte Connected { get; set; }
        public short HoursSinceLastConnection { get; set; }
        public int AccountId { get; set; }
        public PlayerStatus Status { get; set; }
        public int RankId { get; set; }
        public double EnrollmentDate { get; set; }

        public SocialMember(byte breed, bool sex, byte connected, short hoursSinceLastConnection, int accountId, PlayerStatus status, int rankId, double enrollmentDate)
        {
            this.Breed = breed;
            this.Sex = sex;
            this.Connected = connected;
            this.HoursSinceLastConnection = hoursSinceLastConnection;
            this.AccountId = accountId;
            this.Status = status;
            this.RankId = rankId;
            this.EnrollmentDate = enrollmentDate;
        }

        public SocialMember() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteByte(Breed);
            writer.WriteBoolean(Sex);
            writer.WriteByte(Connected);
            writer.WriteShort(HoursSinceLastConnection);
            writer.WriteInt(AccountId);
            var _status = Status ?? new PlayerStatus();
            writer.WriteShort(_status.TypeId);
            _status.Serialize(writer);
            writer.WriteInt(RankId);
            writer.WriteDouble(EnrollmentDate);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Breed = reader.ReadByte();
            Sex = reader.ReadBoolean();
            Connected = reader.ReadByte();
            HoursSinceLastConnection = reader.ReadShort();
            AccountId = reader.ReadInt();
            Status = ProtocolTypeManager.GetInstance<PlayerStatus>(reader.ReadShort());
            Status.Deserialize(reader);
            RankId = reader.ReadInt();
            EnrollmentDate = reader.ReadDouble();
        }
    }
}

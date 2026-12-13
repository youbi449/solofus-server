namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ApplicationPlayerInformation
    {
        public const short Id = 9959;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }
        public string PlayerName { get; set; }
        public byte Breed { get; set; }
        public bool Sex { get; set; }
        public int Level { get; set; }
        public int AccountId { get; set; }
        public string AccountTag { get; set; }
        public string AccountNickname { get; set; }
        public PlayerStatus Status { get; set; }

        public ApplicationPlayerInformation(long playerId, string playerName, byte breed, bool sex, int level, int accountId, string accountTag, string accountNickname, PlayerStatus status)
        {
            this.PlayerId = playerId;
            this.PlayerName = playerName;
            this.Breed = breed;
            this.Sex = sex;
            this.Level = level;
            this.AccountId = accountId;
            this.AccountTag = accountTag;
            this.AccountNickname = accountNickname;
            this.Status = status;
        }

        public ApplicationPlayerInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(PlayerId);
            writer.WriteUTF(PlayerName ?? "");
            writer.WriteByte(Breed);
            writer.WriteBoolean(Sex);
            writer.WriteVarInt(Level);
            writer.WriteVarInt(AccountId);
            writer.WriteUTF(AccountTag ?? "");
            writer.WriteUTF(AccountNickname ?? "");
            (Status ?? new PlayerStatus()).Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            PlayerId = reader.ReadVarLong();
            PlayerName = reader.ReadUTF();
            Breed = reader.ReadByte();
            Sex = reader.ReadBoolean();
            Level = reader.ReadVarInt();
            AccountId = reader.ReadVarInt();
            AccountTag = reader.ReadUTF();
            AccountNickname = reader.ReadUTF();
            Status = new PlayerStatus();
            Status.Deserialize(reader);
        }
    }
}

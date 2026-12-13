namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IdentificationSuccessMessage : Message
    {
        // Dofus 2.73 protocol id (was 22 in 2.51); accountTag replaces nickname/secretQuestion
        public const uint Id = 6104;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool HasRights { get; set; }
        public bool HasReportRight { get; set; }
        public bool HasForceRight { get; set; }
        public bool WasAlreadyConnected { get; set; }
        public string Login { get; set; }
        public AccountTagInformation AccountTag { get; set; }
        public int AccountId { get; set; }
        public sbyte CommunityId { get; set; }
        public double AccountCreation { get; set; }
        public double SubscriptionEndDate { get; set; }
        public byte HavenbagAvailableRoom { get; set; }

        public IdentificationSuccessMessage(bool hasRights, bool hasReportRight, bool hasForceRight, bool wasAlreadyConnected, string login, AccountTagInformation accountTag, int accountId, sbyte communityId, double accountCreation, double subscriptionEndDate, byte havenbagAvailableRoom)
        {
            this.HasRights = hasRights;
            this.HasReportRight = hasReportRight;
            this.HasForceRight = hasForceRight;
            this.WasAlreadyConnected = wasAlreadyConnected;
            this.Login = login;
            this.AccountTag = accountTag;
            this.AccountId = accountId;
            this.CommunityId = communityId;
            this.AccountCreation = accountCreation;
            this.SubscriptionEndDate = subscriptionEndDate;
            this.HavenbagAvailableRoom = havenbagAvailableRoom;
        }

        public IdentificationSuccessMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var flag = new byte();
            flag = BooleanByteWrapper.SetFlag(flag, 0, HasRights);
            flag = BooleanByteWrapper.SetFlag(flag, 1, HasReportRight);
            flag = BooleanByteWrapper.SetFlag(flag, 2, HasForceRight);
            flag = BooleanByteWrapper.SetFlag(flag, 3, WasAlreadyConnected);
            writer.WriteByte(flag);
            writer.WriteUTF(Login);
            AccountTag.Serialize(writer);
            writer.WriteInt(AccountId);
            writer.WriteSByte(CommunityId);
            writer.WriteDouble(AccountCreation);
            writer.WriteDouble(SubscriptionEndDate);
            writer.WriteByte(HavenbagAvailableRoom);
        }

        public override void Deserialize(IDataReader reader)
        {
            var flag = reader.ReadByte();
            HasRights = BooleanByteWrapper.GetFlag(flag, 0);
            HasReportRight = BooleanByteWrapper.GetFlag(flag, 1);
            HasForceRight = BooleanByteWrapper.GetFlag(flag, 2);
            WasAlreadyConnected = BooleanByteWrapper.GetFlag(flag, 3);
            Login = reader.ReadUTF();
            AccountTag = new AccountTagInformation();
            AccountTag.Deserialize(reader);
            AccountId = reader.ReadInt();
            CommunityId = reader.ReadSByte();
            AccountCreation = reader.ReadDouble();
            SubscriptionEndDate = reader.ReadDouble();
            HavenbagAvailableRoom = reader.ReadByte();
        }

    }
}

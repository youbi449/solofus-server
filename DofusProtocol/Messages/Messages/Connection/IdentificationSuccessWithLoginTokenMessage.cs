namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IdentificationSuccessWithLoginTokenMessage : IdentificationSuccessMessage
    {
        // Dofus 2.73 protocol id (was 6209 in 2.51)
        public new const uint Id = 3224;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string LoginToken { get; set; }

        public IdentificationSuccessWithLoginTokenMessage(bool hasRights, bool hasReportRight, bool hasForceRight, bool wasAlreadyConnected, string login, AccountTagInformation accountTag, int accountId, sbyte communityId, double accountCreation, double subscriptionEndDate, byte havenbagAvailableRoom, string loginToken)
            : base(hasRights, hasReportRight, hasForceRight, wasAlreadyConnected, login, accountTag, accountId, communityId, accountCreation, subscriptionEndDate, havenbagAvailableRoom)
        {
            this.LoginToken = loginToken;
        }

        public IdentificationSuccessWithLoginTokenMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteUTF(LoginToken);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            LoginToken = reader.ReadUTF();
        }

    }
}

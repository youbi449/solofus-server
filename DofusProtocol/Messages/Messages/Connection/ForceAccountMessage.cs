namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForceAccountMessage : Message
    {
        public const uint Id = 5654;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int AccountId { get; set; }

        public ForceAccountMessage(int accountId)
        {
            this.AccountId = accountId;
        }

        public ForceAccountMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(AccountId);
        }

        public override void Deserialize(IDataReader reader)
        {
            AccountId = reader.ReadInt();
        }
    }
}

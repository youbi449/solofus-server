namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeStartedWithMultiTabStorageMessage : ExchangeStartedMessage
    {
        public new const uint Id = 4135;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int StorageMaxSlot { get; set; }
        public int TabNumber { get; set; }

        public ExchangeStartedWithMultiTabStorageMessage(int storageMaxSlot, int tabNumber)
        {
            this.StorageMaxSlot = storageMaxSlot;
            this.TabNumber = tabNumber;
        }

        public ExchangeStartedWithMultiTabStorageMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(StorageMaxSlot);
            writer.WriteVarInt(TabNumber);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            StorageMaxSlot = reader.ReadVarInt();
            TabNumber = reader.ReadVarInt();
        }
    }
}

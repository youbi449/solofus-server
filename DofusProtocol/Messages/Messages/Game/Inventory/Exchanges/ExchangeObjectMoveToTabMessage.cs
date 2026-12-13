namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeObjectMoveToTabMessage : Message
    {
        public const uint Id = 1002;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ObjectUID { get; set; }
        public int Quantity { get; set; }
        public int TabNumber { get; set; }

        public ExchangeObjectMoveToTabMessage(int objectUID, int quantity, int tabNumber)
        {
            this.ObjectUID = objectUID;
            this.Quantity = quantity;
            this.TabNumber = tabNumber;
        }

        public ExchangeObjectMoveToTabMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ObjectUID);
            writer.WriteVarInt(Quantity);
            writer.WriteVarInt(TabNumber);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectUID = reader.ReadVarInt();
            Quantity = reader.ReadVarInt();
            TabNumber = reader.ReadVarInt();
        }
    }
}

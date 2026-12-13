namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHouseGenericItemAddedMessage : Message
    {
        public const uint Id = 3696;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjGenericId { get; set; }

        public ExchangeBidHouseGenericItemAddedMessage(uint objGenericId)
        {
            this.ObjGenericId = objGenericId;
        }

        public ExchangeBidHouseGenericItemAddedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjGenericId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjGenericId = reader.ReadVarUInt();
        }

    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHouseGenericItemRemovedMessage : Message
    {
        public const uint Id = 3347;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjGenericId { get; set; }

        public ExchangeBidHouseGenericItemRemovedMessage(uint objGenericId)
        {
            this.ObjGenericId = objGenericId;
        }

        public ExchangeBidHouseGenericItemRemovedMessage() { }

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

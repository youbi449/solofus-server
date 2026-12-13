namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiCancelBidRequestMessage : Message
    {
        public const uint Id = 6447;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long ObjectId { get; set; }
        public byte Type { get; set; }

        public HaapiCancelBidRequestMessage(long objectId, byte type)
        {
            this.ObjectId = objectId;
            this.Type = type;
        }

        public HaapiCancelBidRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(ObjectId);
            writer.WriteByte(Type);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarLong();
            Type = reader.ReadByte();
        }
    }
}

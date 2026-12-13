namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ObjectGroundAddedMessage : Message
    {
        public const uint Id = 3774;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort CellId { get; set; }
        public uint ObjectGID { get; set; }

        public ObjectGroundAddedMessage(ushort cellId, uint objectGID)
        {
            this.CellId = cellId;
            this.ObjectGID = objectGID;
        }

        public ObjectGroundAddedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(CellId);
            writer.WriteVarUInt(ObjectGID);
        }

        public override void Deserialize(IDataReader reader)
        {
            CellId = reader.ReadVarUShort();
            ObjectGID = reader.ReadVarUInt();
        }

    }
}

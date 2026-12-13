namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHouseInListRemovedMessage : Message
    {
        public const uint Id = 4180;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ItemUID { get; set; }
        public uint ObjectGID { get; set; }
        public int ObjectType { get; set; }

        public ExchangeBidHouseInListRemovedMessage(int itemUID, uint objectGID, int objectType)
        {
            this.ItemUID = itemUID;
            this.ObjectGID = objectGID;
            this.ObjectType = objectType;
        }

        public ExchangeBidHouseInListRemovedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(ItemUID);
            writer.WriteVarUInt(ObjectGID);
            writer.WriteInt(ObjectType);
        }

        public override void Deserialize(IDataReader reader)
        {
            ItemUID = reader.ReadInt();
            ObjectGID = reader.ReadVarUInt();
            ObjectType = reader.ReadInt();
        }

    }
}

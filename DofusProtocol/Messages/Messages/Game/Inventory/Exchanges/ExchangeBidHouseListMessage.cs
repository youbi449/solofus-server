namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHouseListMessage : Message
    {
        public const uint Id = 6171;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjectGID { get; set; }
        public bool Follow { get; set; }

        public ExchangeBidHouseListMessage(uint objectGID, bool follow)
        {
            this.ObjectGID = objectGID;
            this.Follow = follow;
        }

        public ExchangeBidHouseListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectGID);
            writer.WriteBoolean(Follow);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectGID = reader.ReadVarUInt();
            Follow = reader.ReadBoolean();
        }

    }
}

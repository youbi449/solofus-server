namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHouseSearchMessage : Message
    {
        public const uint Id = 5862;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjectGID { get; set; }
        public bool Follow { get; set; }

        public ExchangeBidHouseSearchMessage(uint objectGID, bool follow)
        {
            this.ObjectGID = objectGID;
            this.Follow = follow;
        }

        public ExchangeBidHouseSearchMessage() { }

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

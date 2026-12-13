namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidHousePriceMessage : Message
    {
        public const uint Id = 1454;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjectGID { get; set; }

        public ExchangeBidHousePriceMessage(uint objectGID)
        {
            this.ObjectGID = objectGID;
        }

        public ExchangeBidHousePriceMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectGID);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectGID = reader.ReadVarUInt();
        }

    }
}

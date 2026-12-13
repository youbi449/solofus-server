namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeBidPriceMessage : Message
    {
        public const uint Id = 4274;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint GenericId { get; set; }
        public long AveragePrice { get; set; }

        public ExchangeBidPriceMessage(uint genericId, long averagePrice)
        {
            this.GenericId = genericId;
            this.AveragePrice = averagePrice;
        }

        public ExchangeBidPriceMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(GenericId);
            writer.WriteVarLong(AveragePrice);
        }

        public override void Deserialize(IDataReader reader)
        {
            GenericId = reader.ReadVarUInt();
            AveragePrice = reader.ReadVarLong();
        }

    }
}

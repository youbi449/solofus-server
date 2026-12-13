namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StopListenTaxCollectorUpdatesMessage : Message
    {
        public const uint Id = 4576;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }

        public StopListenTaxCollectorUpdatesMessage(double taxCollectorId)
        {
            this.TaxCollectorId = taxCollectorId;
        }

        public StopListenTaxCollectorUpdatesMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
        }
    }
}

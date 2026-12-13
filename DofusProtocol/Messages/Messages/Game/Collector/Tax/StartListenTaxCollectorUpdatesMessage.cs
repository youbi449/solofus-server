namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StartListenTaxCollectorUpdatesMessage : Message
    {
        public const uint Id = 659;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }

        public StartListenTaxCollectorUpdatesMessage(double taxCollectorId)
        {
            this.TaxCollectorId = taxCollectorId;
        }

        public StartListenTaxCollectorUpdatesMessage() { }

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

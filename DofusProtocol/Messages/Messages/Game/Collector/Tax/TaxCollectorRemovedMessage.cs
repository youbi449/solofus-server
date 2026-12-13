namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorRemovedMessage : Message
    {
        public const uint Id = 2310;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double CollectorId { get; set; }

        public TaxCollectorRemovedMessage(double collectorId)
        {
            this.CollectorId = collectorId;
        }

        public TaxCollectorRemovedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(CollectorId);
        }

        public override void Deserialize(IDataReader reader)
        {
            CollectorId = reader.ReadDouble();
        }
    }
}

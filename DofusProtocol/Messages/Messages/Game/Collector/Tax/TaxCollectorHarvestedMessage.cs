namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorHarvestedMessage : Message
    {
        public const uint Id = 3704;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }
        public long HarvesterId { get; set; }
        public string HarvesterName { get; set; }

        public TaxCollectorHarvestedMessage(double taxCollectorId, long harvesterId, string harvesterName)
        {
            this.TaxCollectorId = taxCollectorId;
            this.HarvesterId = harvesterId;
            this.HarvesterName = harvesterName;
        }

        public TaxCollectorHarvestedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
            writer.WriteVarLong(HarvesterId);
            writer.WriteUTF(HarvesterName ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
            HarvesterId = reader.ReadVarLong();
            HarvesterName = reader.ReadUTF();
        }
    }
}

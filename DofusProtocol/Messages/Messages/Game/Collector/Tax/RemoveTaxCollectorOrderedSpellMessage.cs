namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RemoveTaxCollectorOrderedSpellMessage : Message
    {
        public const uint Id = 9951;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }
        public byte Slot { get; set; }

        public RemoveTaxCollectorOrderedSpellMessage(double taxCollectorId, byte slot)
        {
            this.TaxCollectorId = taxCollectorId;
            this.Slot = slot;
        }

        public RemoveTaxCollectorOrderedSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
            writer.WriteByte(Slot);
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
            Slot = reader.ReadByte();
        }
    }
}

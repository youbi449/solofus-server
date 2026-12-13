namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class MoveTaxCollectorOrderedSpellMessage : Message
    {
        public const uint Id = 8918;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }
        public byte MovedFrom { get; set; }
        public byte MovedTo { get; set; }

        public MoveTaxCollectorOrderedSpellMessage(double taxCollectorId, byte movedFrom, byte movedTo)
        {
            this.TaxCollectorId = taxCollectorId;
            this.MovedFrom = movedFrom;
            this.MovedTo = movedTo;
        }

        public MoveTaxCollectorOrderedSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
            writer.WriteByte(MovedFrom);
            writer.WriteByte(MovedTo);
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
            MovedFrom = reader.ReadByte();
            MovedTo = reader.ReadByte();
        }
    }
}

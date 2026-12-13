namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorOrderedSpellUpdatedMessage : Message
    {
        public const uint Id = 2428;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }
        public TaxCollectorOrderedSpell[] TaxCollectorSpells { get; set; }

        public TaxCollectorOrderedSpellUpdatedMessage(double taxCollectorId, TaxCollectorOrderedSpell[] taxCollectorSpells)
        {
            this.TaxCollectorId = taxCollectorId;
            this.TaxCollectorSpells = taxCollectorSpells;
        }

        public TaxCollectorOrderedSpellUpdatedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
            writer.WriteShort((short)(TaxCollectorSpells ?? new TaxCollectorOrderedSpell[0]).Length);
            foreach (var item in TaxCollectorSpells ?? new TaxCollectorOrderedSpell[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
            {
                var count = reader.ReadUShort();
                TaxCollectorSpells = new TaxCollectorOrderedSpell[count];
                for (var i = 0; i < count; i++)
                {
                    TaxCollectorSpells[i] = new TaxCollectorOrderedSpell();
                    TaxCollectorSpells[i].Deserialize(reader);
                }
            }
        }
    }
}

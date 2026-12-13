namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AddTaxCollectorOrderedSpellMessage : Message
    {
        public const uint Id = 8298;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double TaxCollectorId { get; set; }
        public TaxCollectorOrderedSpell Spell { get; set; }

        public AddTaxCollectorOrderedSpellMessage(double taxCollectorId, TaxCollectorOrderedSpell spell)
        {
            this.TaxCollectorId = taxCollectorId;
            this.Spell = spell;
        }

        public AddTaxCollectorOrderedSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TaxCollectorId);
            (Spell ?? new TaxCollectorOrderedSpell()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            TaxCollectorId = reader.ReadDouble();
            Spell = new TaxCollectorOrderedSpell();
            Spell.Deserialize(reader);
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorPresetSpellUpdatedMessage : Message
    {
        public const uint Id = 2628;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Uuid PresetId { get; set; }
        public TaxCollectorOrderedSpell[] TaxCollectorSpells { get; set; }

        public TaxCollectorPresetSpellUpdatedMessage(Uuid presetId, TaxCollectorOrderedSpell[] taxCollectorSpells)
        {
            this.PresetId = presetId;
            this.TaxCollectorSpells = taxCollectorSpells;
        }

        public TaxCollectorPresetSpellUpdatedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (PresetId ?? new Uuid()).Serialize(writer);
            writer.WriteShort((short)(TaxCollectorSpells ?? new TaxCollectorOrderedSpell[0]).Length);
            foreach (var item in TaxCollectorSpells ?? new TaxCollectorOrderedSpell[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            PresetId = new Uuid();
            PresetId.Deserialize(reader);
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

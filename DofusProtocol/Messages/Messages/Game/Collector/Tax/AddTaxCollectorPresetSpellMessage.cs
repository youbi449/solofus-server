namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AddTaxCollectorPresetSpellMessage : Message
    {
        public const uint Id = 6564;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Uuid PresetId { get; set; }
        public TaxCollectorOrderedSpell Spell { get; set; }

        public AddTaxCollectorPresetSpellMessage(Uuid presetId, TaxCollectorOrderedSpell spell)
        {
            this.PresetId = presetId;
            this.Spell = spell;
        }

        public AddTaxCollectorPresetSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (PresetId ?? new Uuid()).Serialize(writer);
            (Spell ?? new TaxCollectorOrderedSpell()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            PresetId = new Uuid();
            PresetId.Deserialize(reader);
            Spell = new TaxCollectorOrderedSpell();
            Spell.Deserialize(reader);
        }
    }
}

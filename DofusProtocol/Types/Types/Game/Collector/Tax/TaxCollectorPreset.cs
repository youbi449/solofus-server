namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorPreset
    {
        public const short Id = 1854;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public Uuid PresetId { get; set; }
        public TaxCollectorOrderedSpell[] Spells { get; set; }
        public CharacterCharacteristics Characteristics { get; set; }

        public TaxCollectorPreset(Uuid presetId, TaxCollectorOrderedSpell[] spells, CharacterCharacteristics characteristics)
        {
            this.PresetId = presetId;
            this.Spells = spells;
            this.Characteristics = characteristics;
        }

        public TaxCollectorPreset() { }

        public virtual void Serialize(IDataWriter writer)
        {
            (PresetId ?? new Uuid()).Serialize(writer);
            writer.WriteShort((short)(Spells ?? new TaxCollectorOrderedSpell[0]).Length);
            foreach (var item in Spells ?? new TaxCollectorOrderedSpell[0])
            {
                item.Serialize(writer);
            }
            (Characteristics ?? new CharacterCharacteristics()).Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            PresetId = new Uuid();
            PresetId.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Spells = new TaxCollectorOrderedSpell[count];
                for (var i = 0; i < count; i++)
                {
                    Spells[i] = new TaxCollectorOrderedSpell();
                    Spells[i].Deserialize(reader);
                }
            }
            Characteristics = new CharacterCharacteristics();
            Characteristics.Deserialize(reader);
        }
    }
}

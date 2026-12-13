namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellsPreset : Preset
    {
        public new const short Id = 6253;
        public override short TypeId
        {
            get { return Id; }
        }
        public SpellsPreset BaseSpellsPreset { get; set; }
        public SpellForPreset[] ForgettableSpells { get; set; }

        public ForgettableSpellsPreset(SpellsPreset baseSpellsPreset, SpellForPreset[] forgettableSpells)
        {
            this.BaseSpellsPreset = baseSpellsPreset;
            this.ForgettableSpells = forgettableSpells;
        }

        public ForgettableSpellsPreset() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (BaseSpellsPreset ?? new SpellsPreset()).Serialize(writer);
            writer.WriteShort((short)(ForgettableSpells ?? new SpellForPreset[0]).Length);
            foreach (var item in ForgettableSpells ?? new SpellForPreset[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            BaseSpellsPreset = new SpellsPreset();
            BaseSpellsPreset.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                ForgettableSpells = new SpellForPreset[count];
                for (var i = 0; i < count; i++)
                {
                    ForgettableSpells[i] = new SpellForPreset();
                    ForgettableSpells[i].Deserialize(reader);
                }
            }
        }
    }
}

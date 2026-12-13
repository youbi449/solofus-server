namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ShortcutObjectIdolsPreset : ShortcutObject
    {
        public short PresetId { get; set; }

        public ShortcutObjectIdolsPreset(sbyte slot, short presetId)
        {
            this.Slot = slot;
            this.PresetId = presetId;
        }

        public ShortcutObjectIdolsPreset() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort(PresetId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            PresetId = reader.ReadShort();
        }

    }
}

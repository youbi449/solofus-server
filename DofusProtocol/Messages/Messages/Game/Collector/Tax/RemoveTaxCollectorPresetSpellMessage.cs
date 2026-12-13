namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RemoveTaxCollectorPresetSpellMessage : Message
    {
        public const uint Id = 5781;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Uuid PresetId { get; set; }
        public byte Slot { get; set; }

        public RemoveTaxCollectorPresetSpellMessage(Uuid presetId, byte slot)
        {
            this.PresetId = presetId;
            this.Slot = slot;
        }

        public RemoveTaxCollectorPresetSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (PresetId ?? new Uuid()).Serialize(writer);
            writer.WriteByte(Slot);
        }

        public override void Deserialize(IDataReader reader)
        {
            PresetId = new Uuid();
            PresetId.Deserialize(reader);
            Slot = reader.ReadByte();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IconPresetSaveRequestMessage : Message
    {
        public const uint Id = 6591;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short PresetId { get; set; }
        public byte SymbolId { get; set; }
        public bool UpdateData { get; set; }

        public IconPresetSaveRequestMessage(short presetId, byte symbolId, bool updateData)
        {
            this.PresetId = presetId;
            this.SymbolId = symbolId;
            this.UpdateData = updateData;
        }

        public IconPresetSaveRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort(PresetId);
            writer.WriteByte(SymbolId);
            writer.WriteBoolean(UpdateData);
        }

        public override void Deserialize(IDataReader reader)
        {
            PresetId = reader.ReadShort();
            SymbolId = reader.ReadByte();
            UpdateData = reader.ReadBoolean();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IconNamedPresetSaveRequestMessage : IconPresetSaveRequestMessage
    {
        public new const uint Id = 6922;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Name { get; set; }
        public byte Type { get; set; }

        public IconNamedPresetSaveRequestMessage(string name, byte type)
        {
            this.Name = name;
            this.Type = type;
        }

        public IconNamedPresetSaveRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteUTF(Name ?? "");
            writer.WriteByte(Type);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Name = reader.ReadUTF();
            Type = reader.ReadByte();
        }
    }
}

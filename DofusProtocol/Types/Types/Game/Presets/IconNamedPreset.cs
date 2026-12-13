namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IconNamedPreset : PresetsContainerPreset
    {
        public new const short Id = 2553;
        public override short TypeId
        {
            get { return Id; }
        }
        public short IconId { get; set; }
        public string Name { get; set; }

        public IconNamedPreset(short iconId, string name)
        {
            this.IconId = iconId;
            this.Name = name;
        }

        public IconNamedPreset() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort(IconId);
            writer.WriteUTF(Name ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            IconId = reader.ReadShort();
            Name = reader.ReadUTF();
        }
    }
}

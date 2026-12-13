namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class InvalidPresetsMessage : Message
    {
        public const uint Id = 1001;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short[] PresetIds { get; set; }

        public InvalidPresetsMessage(short[] presetIds)
        {
            this.PresetIds = presetIds;
        }

        public InvalidPresetsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(PresetIds ?? new short[0]).Length);
            foreach (var item in PresetIds ?? new short[0])
            {
                writer.WriteShort(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                PresetIds = new short[count];
                for (var i = 0; i < count; i++)
                {
                    PresetIds[i] = reader.ReadShort();
                }
            }
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorPresetsMessage : Message
    {
        public const uint Id = 9900;
        public override uint MessageId
        {
            get { return Id; }
        }
        public TaxCollectorPreset[] Presets { get; set; }

        public TaxCollectorPresetsMessage(TaxCollectorPreset[] presets)
        {
            this.Presets = presets;
        }

        public TaxCollectorPresetsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Presets ?? new TaxCollectorPreset[0]).Length);
            foreach (var item in Presets ?? new TaxCollectorPreset[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Presets = new TaxCollectorPreset[count];
                for (var i = 0; i < count; i++)
                {
                    Presets[i] = new TaxCollectorPreset();
                    Presets[i].Deserialize(reader);
                }
            }
        }
    }
}

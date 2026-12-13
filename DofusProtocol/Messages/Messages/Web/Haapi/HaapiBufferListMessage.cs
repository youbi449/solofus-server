namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiBufferListMessage : Message
    {
        public const uint Id = 3;
        public override uint MessageId
        {
            get { return Id; }
        }
        public BufferInformation[] Buffers { get; set; }

        public HaapiBufferListMessage(BufferInformation[] buffers)
        {
            this.Buffers = buffers;
        }

        public HaapiBufferListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Buffers ?? new BufferInformation[0]).Length);
            foreach (var item in Buffers ?? new BufferInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Buffers = new BufferInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Buffers[i] = new BufferInformation();
                    Buffers[i].Deserialize(reader);
                }
            }
        }
    }
}

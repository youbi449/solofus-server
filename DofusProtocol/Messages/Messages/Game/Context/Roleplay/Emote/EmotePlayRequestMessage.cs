namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class EmotePlayRequestMessage : Message
    {
        public const uint Id = 7754;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }

        public EmotePlayRequestMessage(ushort emoteId)
        {
            this.EmoteId = emoteId;
        }

        public EmotePlayRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)EmoteId);
        }

        public override void Deserialize(IDataReader reader)
        {
            EmoteId = reader.ReadUShort();
        }

    }
}

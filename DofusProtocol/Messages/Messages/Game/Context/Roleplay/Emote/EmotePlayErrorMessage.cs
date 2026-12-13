namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class EmotePlayErrorMessage : Message
    {
        public const uint Id = 7853;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }

        public EmotePlayErrorMessage(ushort emoteId)
        {
            this.EmoteId = emoteId;
        }

        public EmotePlayErrorMessage() { }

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

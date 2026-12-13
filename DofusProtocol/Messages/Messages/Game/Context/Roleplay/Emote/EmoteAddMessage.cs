namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class EmoteAddMessage : Message
    {
        public const uint Id = 2112;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }

        public EmoteAddMessage(ushort emoteId)
        {
            this.EmoteId = emoteId;
        }

        public EmoteAddMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)EmoteId);
        }

        public override void Deserialize(IDataReader reader)
        {
            EmoteId = (ushort)reader.ReadShort();
        }

    }
}

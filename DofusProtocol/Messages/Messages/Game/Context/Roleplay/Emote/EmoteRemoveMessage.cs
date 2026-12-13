namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class EmoteRemoveMessage : Message
    {
        public const uint Id = 4524;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }

        public EmoteRemoveMessage(ushort emoteId)
        {
            this.EmoteId = emoteId;
        }

        public EmoteRemoveMessage() { }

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

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChatKolizeumServerMessage : ChatServerMessage
    {
        public new const uint Id = 942;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short OriginServerId { get; set; }

        public ChatKolizeumServerMessage(short originServerId)
        {
            this.OriginServerId = originServerId;
        }

        public ChatKolizeumServerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort(OriginServerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            OriginServerId = reader.ReadShort();
        }
    }
}

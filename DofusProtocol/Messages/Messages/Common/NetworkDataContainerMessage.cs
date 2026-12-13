namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class NetworkDataContainerMessage : Message
    {
        public const uint Id = 2;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte[] Content { get; set; }

        public NetworkDataContainerMessage(byte[] content)
        {
            Content = content ?? new byte[0];
        }

        public NetworkDataContainerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBytes(Content ?? new byte[0]);
        }

        public override void Deserialize(IDataReader reader)
        {
            var contentLen = reader.ReadVarInt();
            Content = reader.ReadBytes(contentLen);
        }

    }
}

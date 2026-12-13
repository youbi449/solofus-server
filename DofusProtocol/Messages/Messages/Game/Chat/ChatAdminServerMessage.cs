namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ChatAdminServerMessage : ChatServerMessage
    {
        public new const uint Id = 2080;
        public override uint MessageId
        {
            get { return Id; }
        }

        public ChatAdminServerMessage(sbyte channel, string content, int timestamp, string fingerprint, double senderId, string senderName, string prefix, int senderAccountId)
            : base(channel, content, timestamp, fingerprint, senderId, senderName, prefix, senderAccountId)
        {
        }

        public ChatAdminServerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
        }
    }
}

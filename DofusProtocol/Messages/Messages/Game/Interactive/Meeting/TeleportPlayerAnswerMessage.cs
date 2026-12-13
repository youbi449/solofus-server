namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TeleportPlayerAnswerMessage : Message
    {
        public const uint Id = 4603;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accept { get; set; }
        public long RequesterId { get; set; }

        public TeleportPlayerAnswerMessage(bool accept, long requesterId)
        {
            this.Accept = accept;
            this.RequesterId = requesterId;
        }

        public TeleportPlayerAnswerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Accept);
            writer.WriteVarLong(RequesterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            Accept = reader.ReadBoolean();
            RequesterId = reader.ReadVarLong();
        }
    }
}

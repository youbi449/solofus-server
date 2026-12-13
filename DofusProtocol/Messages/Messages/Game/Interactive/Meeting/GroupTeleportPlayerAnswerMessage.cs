namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GroupTeleportPlayerAnswerMessage : Message
    {
        public const uint Id = 1816;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accept { get; set; }
        public long RequesterId { get; set; }

        public GroupTeleportPlayerAnswerMessage(bool accept, long requesterId)
        {
            this.Accept = accept;
            this.RequesterId = requesterId;
        }

        public GroupTeleportPlayerAnswerMessage() { }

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

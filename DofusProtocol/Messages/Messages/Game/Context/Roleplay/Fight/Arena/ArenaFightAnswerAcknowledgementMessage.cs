namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ArenaFightAnswerAcknowledgementMessage : Message
    {
        public const uint Id = 2033;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Acknowledged { get; set; }

        public ArenaFightAnswerAcknowledgementMessage(bool acknowledged)
        {
            this.Acknowledged = acknowledged;
        }

        public ArenaFightAnswerAcknowledgementMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Acknowledged);
        }

        public override void Deserialize(IDataReader reader)
        {
            Acknowledged = reader.ReadBoolean();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceApplicationAnswerMessage : Message
    {
        public const uint Id = 9692;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accepted { get; set; }
        public long PlayerId { get; set; }

        public AllianceApplicationAnswerMessage(bool accepted, long playerId)
        {
            this.Accepted = accepted;
            this.PlayerId = playerId;
        }

        public AllianceApplicationAnswerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Accepted);
            writer.WriteVarLong(PlayerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            Accepted = reader.ReadBoolean();
            PlayerId = reader.ReadVarLong();
        }
    }
}

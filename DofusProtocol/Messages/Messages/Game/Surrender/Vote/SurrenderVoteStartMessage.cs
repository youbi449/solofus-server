namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteStartMessage : Message
    {
        public const uint Id = 6177;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool AlreadyCastedVote { get; set; }
        public int NumberOfParticipants { get; set; }
        public int CastedVoteNumber { get; set; }
        public int VoteDuration { get; set; }

        public SurrenderVoteStartMessage(bool alreadyCastedVote, int numberOfParticipants, int castedVoteNumber, int voteDuration)
        {
            this.AlreadyCastedVote = alreadyCastedVote;
            this.NumberOfParticipants = numberOfParticipants;
            this.CastedVoteNumber = castedVoteNumber;
            this.VoteDuration = voteDuration;
        }

        public SurrenderVoteStartMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(AlreadyCastedVote);
            writer.WriteInt(NumberOfParticipants);
            writer.WriteInt(CastedVoteNumber);
            writer.WriteInt(VoteDuration);
        }

        public override void Deserialize(IDataReader reader)
        {
            AlreadyCastedVote = reader.ReadBoolean();
            NumberOfParticipants = reader.ReadInt();
            CastedVoteNumber = reader.ReadInt();
            VoteDuration = reader.ReadInt();
        }
    }
}

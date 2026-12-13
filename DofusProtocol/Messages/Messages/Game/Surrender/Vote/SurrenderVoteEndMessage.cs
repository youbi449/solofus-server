namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteEndMessage : Message
    {
        public const uint Id = 6083;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool VoteResult { get; set; }

        public SurrenderVoteEndMessage(bool voteResult)
        {
            this.VoteResult = voteResult;
        }

        public SurrenderVoteEndMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(VoteResult);
        }

        public override void Deserialize(IDataReader reader)
        {
            VoteResult = reader.ReadBoolean();
        }
    }
}

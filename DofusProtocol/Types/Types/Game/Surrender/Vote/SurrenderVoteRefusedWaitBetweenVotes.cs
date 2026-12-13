namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteRefusedWaitBetweenVotes : SurrenderVoteRefused
    {
        public new const short Id = 5188;
        public override short TypeId
        {
            get { return Id; }
        }
        public int NextVoteTimestamp { get; set; }

        public SurrenderVoteRefusedWaitBetweenVotes(int nextVoteTimestamp)
        {
            this.NextVoteTimestamp = nextVoteTimestamp;
        }

        public SurrenderVoteRefusedWaitBetweenVotes() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(NextVoteTimestamp);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            NextVoteTimestamp = reader.ReadInt();
        }
    }
}

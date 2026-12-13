namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteRefusedBeforeTurn : SurrenderVoteRefused
    {
        public new const short Id = 9709;
        public override short TypeId
        {
            get { return Id; }
        }
        public int MinTurnForSurrenderVote { get; set; }

        public SurrenderVoteRefusedBeforeTurn(int minTurnForSurrenderVote)
        {
            this.MinTurnForSurrenderVote = minTurnForSurrenderVote;
        }

        public SurrenderVoteRefusedBeforeTurn() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(MinTurnForSurrenderVote);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            MinTurnForSurrenderVote = reader.ReadInt();
        }
    }
}

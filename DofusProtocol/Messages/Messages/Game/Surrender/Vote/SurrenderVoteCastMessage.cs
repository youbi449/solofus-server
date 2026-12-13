namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteCastMessage : Message
    {
        public const uint Id = 4209;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Vote { get; set; }

        public SurrenderVoteCastMessage(bool vote)
        {
            this.Vote = vote;
        }

        public SurrenderVoteCastMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Vote);
        }

        public override void Deserialize(IDataReader reader)
        {
            Vote = reader.ReadBoolean();
        }
    }
}

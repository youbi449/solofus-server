namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRankUpdateRequestMessage : Message
    {
        public const uint Id = 64;
        public override uint MessageId
        {
            get { return Id; }
        }
        public RankInformation Rank { get; set; }

        public AllianceRankUpdateRequestMessage(RankInformation rank)
        {
            this.Rank = rank;
        }

        public AllianceRankUpdateRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Rank ?? new RankInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Rank = new RankInformation();
            Rank.Deserialize(reader);
        }
    }
}

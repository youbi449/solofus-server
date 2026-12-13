namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class UpdateGuildRankRequestMessage : Message
    {
        public const uint Id = 9846;
        public override uint MessageId
        {
            get { return Id; }
        }
        public RankInformation Rank { get; set; }

        public UpdateGuildRankRequestMessage(RankInformation rank)
        {
            this.Rank = rank;
        }

        public UpdateGuildRankRequestMessage() { }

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

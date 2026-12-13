namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceChangeMemberRankMessage : Message
    {
        public const uint Id = 1892;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long MemberId { get; set; }
        public int RankId { get; set; }

        public AllianceChangeMemberRankMessage(long memberId, int rankId)
        {
            this.MemberId = memberId;
            this.RankId = rankId;
        }

        public AllianceChangeMemberRankMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(MemberId);
            writer.WriteVarInt(RankId);
        }

        public override void Deserialize(IDataReader reader)
        {
            MemberId = reader.ReadVarLong();
            RankId = reader.ReadVarInt();
        }
    }
}

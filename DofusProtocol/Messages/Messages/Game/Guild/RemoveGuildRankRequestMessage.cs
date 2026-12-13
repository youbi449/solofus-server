namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RemoveGuildRankRequestMessage : Message
    {
        public const uint Id = 5524;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int RankId { get; set; }
        public int NewRankId { get; set; }

        public RemoveGuildRankRequestMessage(int rankId, int newRankId)
        {
            this.RankId = rankId;
            this.NewRankId = newRankId;
        }

        public RemoveGuildRankRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(RankId);
            writer.WriteVarInt(NewRankId);
        }

        public override void Deserialize(IDataReader reader)
        {
            RankId = reader.ReadVarInt();
            NewRankId = reader.ReadVarInt();
        }
    }
}

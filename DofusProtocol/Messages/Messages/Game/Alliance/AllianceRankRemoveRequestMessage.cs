namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRankRemoveRequestMessage : Message
    {
        public const uint Id = 3428;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int RankId { get; set; }
        public int NewRankId { get; set; }

        public AllianceRankRemoveRequestMessage(int rankId, int newRankId)
        {
            this.RankId = rankId;
            this.NewRankId = newRankId;
        }

        public AllianceRankRemoveRequestMessage() { }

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

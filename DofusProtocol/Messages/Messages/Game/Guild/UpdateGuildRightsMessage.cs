namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class UpdateGuildRightsMessage : Message
    {
        public const uint Id = 3888;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int RankId { get; set; }
        public int[] Rights { get; set; }

        public UpdateGuildRightsMessage(int rankId, int[] rights)
        {
            this.RankId = rankId;
            this.Rights = rights;
        }

        public UpdateGuildRightsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(RankId);
            writer.WriteShort((short)(Rights ?? new int[0]).Length);
            foreach (var item in Rights ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            RankId = reader.ReadVarInt();
            {
                var count = reader.ReadUShort();
                Rights = new int[count];
                for (var i = 0; i < count; i++)
                {
                    Rights[i] = reader.ReadVarInt();
                }
            }
        }
    }
}

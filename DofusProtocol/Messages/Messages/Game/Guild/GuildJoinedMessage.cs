namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildJoinedMessage : Message
    {
        public const uint Id = 2814;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildInformations GuildInfo { get; set; }
        public uint RankId { get; set; }

        public GuildJoinedMessage(GuildInformations guildInfo, uint rankId)
        {
            this.GuildInfo = guildInfo;
            this.RankId = rankId;
        }

        public GuildJoinedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            GuildInfo.Serialize(writer);
            writer.WriteVarUInt(RankId);
        }

        public override void Deserialize(IDataReader reader)
        {
            GuildInfo = new GuildInformations();
            GuildInfo.Deserialize(reader);
            RankId = reader.ReadVarUInt();
        }

    }
}

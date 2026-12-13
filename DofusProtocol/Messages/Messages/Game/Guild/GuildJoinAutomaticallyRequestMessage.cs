namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildJoinAutomaticallyRequestMessage : Message
    {
        public const uint Id = 2737;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int GuildId { get; set; }

        public GuildJoinAutomaticallyRequestMessage(int guildId)
        {
            this.GuildId = guildId;
        }

        public GuildJoinAutomaticallyRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(GuildId);
        }

        public override void Deserialize(IDataReader reader)
        {
            GuildId = reader.ReadInt();
        }
    }
}

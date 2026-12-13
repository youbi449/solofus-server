namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildCreationValidMessage : Message
    {
        public const uint Id = 1720;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string GuildName { get; set; }
        public SocialEmblem GuildEmblem { get; set; }

        public GuildCreationValidMessage(string guildName, SocialEmblem guildEmblem)
        {
            this.GuildName = guildName;
            this.GuildEmblem = guildEmblem;
        }

        public GuildCreationValidMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(GuildName);
            GuildEmblem.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            GuildName = reader.ReadUTF();
            GuildEmblem = new SocialEmblem();
            GuildEmblem.Deserialize(reader);
        }

    }
}

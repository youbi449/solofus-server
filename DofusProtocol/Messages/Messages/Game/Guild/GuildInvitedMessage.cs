namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildInvitedMessage : Message
    {
        public const uint Id = 4003;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string RecruterName { get; set; }
        public GuildInformations GuildInfo { get; set; }

        public GuildInvitedMessage(string recruterName, GuildInformations guildInfo)
        {
            this.RecruterName = recruterName;
            this.GuildInfo = guildInfo;
        }

        public GuildInvitedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(RecruterName);
            GuildInfo.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            RecruterName = reader.ReadUTF();
            GuildInfo = new GuildInformations();
            GuildInfo.Deserialize(reader);
        }

    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildApplicationIsAnsweredMessage : Message
    {
        public const uint Id = 3637;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accepted { get; set; }
        public GuildInformations GuildInformation { get; set; }

        public GuildApplicationIsAnsweredMessage(bool accepted, GuildInformations guildInformation)
        {
            this.Accepted = accepted;
            this.GuildInformation = guildInformation;
        }

        public GuildApplicationIsAnsweredMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Accepted);
            (GuildInformation ?? new GuildInformations()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Accepted = reader.ReadBoolean();
            GuildInformation = new GuildInformations();
            GuildInformation.Deserialize(reader);
        }
    }
}

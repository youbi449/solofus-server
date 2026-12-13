namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPlayerApplicationInformationMessage : GuildPlayerApplicationAbstractMessage
    {
        public new const uint Id = 656;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildInformations GuildInformation { get; set; }
        public SocialApplicationInformation Apply { get; set; }

        public GuildPlayerApplicationInformationMessage(GuildInformations guildInformation, SocialApplicationInformation apply)
        {
            this.GuildInformation = guildInformation;
            this.Apply = apply;
        }

        public GuildPlayerApplicationInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (GuildInformation ?? new GuildInformations()).Serialize(writer);
            (Apply ?? new SocialApplicationInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            GuildInformation = new GuildInformations();
            GuildInformation.Deserialize(reader);
            Apply = new SocialApplicationInformation();
            Apply.Deserialize(reader);
        }
    }
}

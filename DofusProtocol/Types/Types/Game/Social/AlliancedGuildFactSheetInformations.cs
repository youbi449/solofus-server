namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlliancedGuildFactSheetInformations : GuildInformations
    {
        public BasicNamedAllianceInformations AllianceInfos { get; set; }

        public AlliancedGuildFactSheetInformations(uint guildId, string guildName, byte guildLevel, SocialEmblem guildEmblem, BasicNamedAllianceInformations allianceInfos)
        {
            this.GuildId = guildId;
            this.GuildName = guildName;
            this.GuildLevel = guildLevel;
            this.GuildEmblem = guildEmblem;
            this.AllianceInfos = allianceInfos;
        }

        public AlliancedGuildFactSheetInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            AllianceInfos.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceInfos = new BasicNamedAllianceInformations();
            AllianceInfos.Deserialize(reader);
        }

    }
}

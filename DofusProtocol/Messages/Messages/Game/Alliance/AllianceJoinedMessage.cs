namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceJoinedMessage : Message
    {
        public const uint Id = 5220;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceInformation AllianceInfo { get; set; }
        public bool Enabled { get; set; }
        public uint RankId { get; set; }
        public uint LeadingGuildId { get; set; }

        public AllianceJoinedMessage(AllianceInformation allianceInfo, bool enabled, uint leadingGuildId)
        {
            this.AllianceInfo = allianceInfo;
            this.Enabled = enabled;
            this.LeadingGuildId = leadingGuildId;
        }

        public AllianceJoinedMessage(AllianceInformation allianceInfo, uint rankId)
        {
            this.AllianceInfo = allianceInfo;
            this.RankId = rankId;
        }

        public AllianceJoinedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            AllianceInfo.Serialize(writer);
            writer.WriteVarUInt(RankId);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceInfo = new AllianceInformation();
            AllianceInfo.Deserialize(reader);
            RankId = reader.ReadVarUInt();
        }

    }
}

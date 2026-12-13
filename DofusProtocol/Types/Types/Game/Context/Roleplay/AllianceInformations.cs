namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceInformations : BasicNamedAllianceInformations
    {
        public SocialEmblem AllianceEmblem { get; set; }

        public AllianceInformations(uint allianceId, string allianceTag, string allianceName, SocialEmblem allianceEmblem)
        {
            this.AllianceId = allianceId;
            this.AllianceTag = allianceTag;
            this.AllianceName = allianceName;
            this.AllianceEmblem = allianceEmblem;
        }

        public AllianceInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            AllianceEmblem.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceEmblem = new SocialEmblem();
            AllianceEmblem.Deserialize(reader);
        }

    }
}

namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceInformation : BasicNamedAllianceInformations
    {
        public new const short Id = 1197;
        public override short TypeId
        {
            get { return Id; }
        }
        public SocialEmblem AllianceEmblem { get; set; }

        public AllianceInformation(SocialEmblem allianceEmblem)
        {
            this.AllianceEmblem = allianceEmblem;
        }

        public AllianceInformation()
        {
            AllianceId = 0;
            AllianceTag = string.Empty;
            AllianceName = string.Empty;
            AllianceEmblem = new SocialEmblem();
        }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (AllianceEmblem ?? new SocialEmblem()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceEmblem = new SocialEmblem();
            AllianceEmblem.Deserialize(reader);
        }
    }
}

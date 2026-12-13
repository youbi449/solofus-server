namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceModificationEmblemValidMessage : Message
    {
        public const uint Id = 5179;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialEmblem Alliancemblem { get; set; }

        public AllianceModificationEmblemValidMessage(SocialEmblem alliancemblem)
        {
            this.Alliancemblem = alliancemblem;
        }

        public AllianceModificationEmblemValidMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            Alliancemblem.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Alliancemblem = new SocialEmblem();
            Alliancemblem.Deserialize(reader);
        }

    }
}

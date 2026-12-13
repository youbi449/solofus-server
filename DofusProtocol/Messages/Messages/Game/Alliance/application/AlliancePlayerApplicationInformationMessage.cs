namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlliancePlayerApplicationInformationMessage : AlliancePlayerApplicationAbstractMessage
    {
        public new const uint Id = 9706;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceInformation AllianceInformation { get; set; }
        public SocialApplicationInformation Apply { get; set; }

        public AlliancePlayerApplicationInformationMessage(AllianceInformation allianceInformation, SocialApplicationInformation apply)
        {
            this.AllianceInformation = allianceInformation;
            this.Apply = apply;
        }

        public AlliancePlayerApplicationInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (AllianceInformation ?? new AllianceInformation()).Serialize(writer);
            (Apply ?? new SocialApplicationInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            AllianceInformation = new AllianceInformation();
            AllianceInformation.Deserialize(reader);
            Apply = new SocialApplicationInformation();
            Apply.Deserialize(reader);
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceApplicationIsAnsweredMessage : Message
    {
        public const uint Id = 4844;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accepted { get; set; }
        public AllianceInformation AllianceInformation { get; set; }

        public AllianceApplicationIsAnsweredMessage(bool accepted, AllianceInformation allianceInformation)
        {
            this.Accepted = accepted;
            this.AllianceInformation = allianceInformation;
        }

        public AllianceApplicationIsAnsweredMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Accepted);
            (AllianceInformation ?? new AllianceInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Accepted = reader.ReadBoolean();
            AllianceInformation = new AllianceInformation();
            AllianceInformation.Deserialize(reader);
        }
    }
}

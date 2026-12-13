namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceJoinAutomaticallyRequestMessage : Message
    {
        public const uint Id = 468;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int AllianceId { get; set; }

        public AllianceJoinAutomaticallyRequestMessage(int allianceId)
        {
            this.AllianceId = allianceId;
        }

        public AllianceJoinAutomaticallyRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(AllianceId);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceId = reader.ReadInt();
        }
    }
}

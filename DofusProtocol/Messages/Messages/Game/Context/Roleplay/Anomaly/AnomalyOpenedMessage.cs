namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AnomalyOpenedMessage : Message
    {
        public const uint Id = 1124;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short SubAreaId { get; set; }

        public AnomalyOpenedMessage(short subAreaId)
        {
            this.SubAreaId = subAreaId;
        }

        public AnomalyOpenedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(SubAreaId);
        }

        public override void Deserialize(IDataReader reader)
        {
            SubAreaId = reader.ReadVarShort();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AnomalyStateMessage : Message
    {
        public const uint Id = 9316;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort SubAreaId { get; set; }
        public bool Open { get; set; }
        public ulong ClosingTime { get; set; }

        public AnomalyStateMessage(ushort subAreaId, bool open, ulong closingTime)
        {
            this.SubAreaId = subAreaId;
            this.Open = open;
            this.ClosingTime = closingTime;
        }

        public AnomalyStateMessage(bool open, ulong closingTime)
        {
            this.Open = open;
            this.ClosingTime = closingTime;
        }

        public AnomalyStateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(SubAreaId);
            writer.WriteBoolean(Open);
            writer.WriteVarULong(ClosingTime);
        }

        public override void Deserialize(IDataReader reader)
        {
            SubAreaId = reader.ReadVarUShort();
            Open = reader.ReadBoolean();
            ClosingTime = reader.ReadVarULong();
        }

    }
}

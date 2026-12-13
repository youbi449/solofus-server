namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PaginationAnswerAbstractMessage : Message
    {
        public const uint Id = 1468;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double Offset { get; set; }
        public uint Count { get; set; }
        public uint Total { get; set; }

        public PaginationAnswerAbstractMessage(double offset, uint count, uint total)
        {
            this.Offset = offset;
            this.Count = count;
            this.Total = total;
        }

        public PaginationAnswerAbstractMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(Offset);
            writer.WriteUInt(Count);
            writer.WriteUInt(Total);
        }

        public override void Deserialize(IDataReader reader)
        {
            Offset = reader.ReadDouble();
            Count = reader.ReadUInt();
            Total = reader.ReadUInt();
        }
    }
}

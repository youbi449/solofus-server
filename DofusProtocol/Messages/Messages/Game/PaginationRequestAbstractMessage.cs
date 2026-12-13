namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PaginationRequestAbstractMessage : Message
    {
        public const uint Id = 6633;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double Offset { get; set; }
        public uint Count { get; set; }

        public PaginationRequestAbstractMessage(double offset, uint count)
        {
            this.Offset = offset;
            this.Count = count;
        }

        public PaginationRequestAbstractMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(Offset);
            writer.WriteUInt(Count);
        }

        public override void Deserialize(IDataReader reader)
        {
            Offset = reader.ReadDouble();
            Count = reader.ReadUInt();
        }
    }
}

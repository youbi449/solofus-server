namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlignmentWarEffortInformation
    {
        public const short Id = 6941;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public byte AlignmentSide { get; set; }
        public long AlignmentWarEffort { get; set; }

        public AlignmentWarEffortInformation(byte alignmentSide, long alignmentWarEffort)
        {
            this.AlignmentSide = alignmentSide;
            this.AlignmentWarEffort = alignmentWarEffort;
        }

        public AlignmentWarEffortInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteByte(AlignmentSide);
            writer.WriteVarLong(AlignmentWarEffort);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            AlignmentSide = reader.ReadByte();
            AlignmentWarEffort = reader.ReadVarLong();
        }
    }
}

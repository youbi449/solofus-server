namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeTargetInformation
    {
        public const short Id = 4052;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public double TargetId { get; set; }
        public short TargetCell { get; set; }

        public ChallengeTargetInformation(double targetId, short targetCell)
        {
            this.TargetId = targetId;
            this.TargetCell = targetCell;
        }

        public ChallengeTargetInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(TargetId);
            writer.WriteShort(TargetCell);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            TargetId = reader.ReadDouble();
            TargetCell = reader.ReadShort();
        }
    }
}

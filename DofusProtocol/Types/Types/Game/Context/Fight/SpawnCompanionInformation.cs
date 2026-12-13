namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SpawnCompanionInformation : SpawnInformation
    {
        public new const short Id = 4847;
        public override short TypeId
        {
            get { return Id; }
        }
        public byte ModelId { get; set; }
        public short Level { get; set; }
        public double SummonerId { get; set; }
        public double OwnerId { get; set; }

        public SpawnCompanionInformation(byte modelId, short level, double summonerId, double ownerId)
        {
            this.ModelId = modelId;
            this.Level = level;
            this.SummonerId = summonerId;
            this.OwnerId = ownerId;
        }

        public SpawnCompanionInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteByte(ModelId);
            writer.WriteVarShort(Level);
            writer.WriteDouble(SummonerId);
            writer.WriteDouble(OwnerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            ModelId = reader.ReadByte();
            Level = reader.ReadVarShort();
            SummonerId = reader.ReadDouble();
            OwnerId = reader.ReadDouble();
        }
    }
}

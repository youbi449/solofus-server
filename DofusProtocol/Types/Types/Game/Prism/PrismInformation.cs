namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismInformation
    {
        public const short Id  = 65;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public sbyte @typeId { get; set; }
        public sbyte State { get; set; }
        public int NextVulnerabilityDate { get; set; }
        public int PlacementDate { get; set; }
        public uint RewardTokenCount { get; set; }
        public int NuggetsCount { get; set; }
        public int Durability { get; set; }
        public double NextEvolutionDate { get; set; }

        public PrismInformation(sbyte @typeId, sbyte state, int nextVulnerabilityDate, int placementDate, uint rewardTokenCount)
        {
            this.@typeId = @typeId;
            this.State = state;
            this.NextVulnerabilityDate = nextVulnerabilityDate;
            this.PlacementDate = placementDate;
            this.RewardTokenCount = rewardTokenCount;
        }

        public PrismInformation(sbyte state, int placementDate, int nuggetsCount, int durability, double nextEvolutionDate)
        {
            this.State = state;
            this.PlacementDate = placementDate;
            this.NuggetsCount = nuggetsCount;
            this.Durability = durability;
            this.NextEvolutionDate = nextEvolutionDate;
        }

        public PrismInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteByte((byte)State);
            writer.WriteInt(PlacementDate);
            writer.WriteVarInt(NuggetsCount);
            writer.WriteInt(Durability);
            writer.WriteDouble(NextEvolutionDate);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            State = (sbyte)reader.ReadByte();
            PlacementDate = reader.ReadInt();
            NuggetsCount = reader.ReadVarInt();
            Durability = reader.ReadInt();
            NextEvolutionDate = reader.ReadDouble();
        }

    }
}

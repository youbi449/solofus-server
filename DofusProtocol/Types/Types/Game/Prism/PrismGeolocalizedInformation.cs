namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismGeolocalizedInformation
    {
        public const short Id = 9281;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ushort SubAreaId { get; set; }
        public uint AllianceId { get; set; }
        public short WorldX { get; set; }
        public short WorldY { get; set; }
        public double MapId { get; set; }
        public PrismInformation Prism { get; set; }

        public PrismGeolocalizedInformation(ushort subAreaId, uint allianceId, short worldX, short worldY, double mapId, PrismInformation prism)
        {
            this.SubAreaId = subAreaId;
            this.AllianceId = allianceId;
            this.WorldX = worldX;
            this.WorldY = worldY;
            this.MapId = mapId;
            this.Prism = prism;
        }

        public PrismGeolocalizedInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(SubAreaId);
            writer.WriteVarInt((int)AllianceId);
            writer.WriteShort(WorldX);
            writer.WriteShort(WorldY);
            writer.WriteDouble(MapId);
            writer.WriteShort(Prism.TypeId);
            Prism.Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SubAreaId = reader.ReadVarUShort();
            AllianceId = (uint)reader.ReadVarInt();
            WorldX = reader.ReadShort();
            WorldY = reader.ReadShort();
            MapId = reader.ReadDouble();
            Prism = ProtocolTypeManager.GetInstance<PrismInformation>(reader.ReadShort());
            Prism.Deserialize(reader);
        }

    }
}

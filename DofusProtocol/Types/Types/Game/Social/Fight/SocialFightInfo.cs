namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialFightInfo
    {
        public const short Id = 2355;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public short FightId { get; set; }
        public byte FightType { get; set; }
        public double MapId { get; set; }

        public SocialFightInfo(short fightId, byte fightType, double mapId)
        {
            this.FightId = fightId;
            this.FightType = fightType;
            this.MapId = mapId;
        }

        public SocialFightInfo() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(FightId);
            writer.WriteByte(FightType);
            writer.WriteDouble(MapId);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            FightId = reader.ReadVarShort();
            FightType = reader.ReadByte();
            MapId = reader.ReadDouble();
        }
    }
}

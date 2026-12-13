namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PartyEntityMemberInformation : PartyEntityBaseInformation
    {
        public new const short Id = 118;
        public override short TypeId
        {
            get { return Id; }
        }
        public ushort Initiative { get; set; }
        public uint LifePoints { get; set; }
        public uint MaxLifePoints { get; set; }
        public ushort Prospecting { get; set; }
        public byte RegenRate { get; set; }

        public PartyEntityMemberInformation(sbyte indexId, sbyte entityModelId, EntityLook entityLook, ushort initiative, uint lifePoints, uint maxLifePoints, ushort prospecting, byte regenRate)
        {
            this.IndexId = indexId;
            this.EntityModelId = entityModelId;
            this.EntityLook = entityLook;
            this.Initiative = initiative;
            this.LifePoints = lifePoints;
            this.MaxLifePoints = maxLifePoints;
            this.Prospecting = prospecting;
            this.RegenRate = regenRate;
        }

        public PartyEntityMemberInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt((int)Initiative);
            writer.WriteVarInt((int)LifePoints);
            writer.WriteVarInt((int)MaxLifePoints);
            writer.WriteVarInt((int)Prospecting);
            writer.WriteByte(RegenRate);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Initiative = (ushort)reader.ReadVarInt();
            LifePoints = (uint)reader.ReadVarInt();
            MaxLifePoints = (uint)reader.ReadVarInt();
            Prospecting = (ushort)reader.ReadVarInt();
            RegenRate = reader.ReadByte();
        }

    }
}

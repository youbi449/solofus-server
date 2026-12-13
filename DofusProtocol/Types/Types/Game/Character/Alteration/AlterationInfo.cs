namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlterationInfo
    {
        public const short Id = 2959;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint AlterationId { get; set; }
        public double CreationTime { get; set; }
        public byte ExpirationType { get; set; }
        public double ExpirationValue { get; set; }
        public ObjectEffect[] Effects { get; set; }

        public AlterationInfo(uint alterationId, double creationTime, byte expirationType, double expirationValue, ObjectEffect[] effects)
        {
            this.AlterationId = alterationId;
            this.CreationTime = creationTime;
            this.ExpirationType = expirationType;
            this.ExpirationValue = expirationValue;
            this.Effects = effects;
        }

        public AlterationInfo() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUInt(AlterationId);
            writer.WriteDouble(CreationTime);
            writer.WriteByte(ExpirationType);
            writer.WriteDouble(ExpirationValue);
            writer.WriteShort((short)(Effects ?? new ObjectEffect[0]).Length);
            foreach (var item in Effects ?? new ObjectEffect[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            AlterationId = reader.ReadUInt();
            CreationTime = reader.ReadDouble();
            ExpirationType = reader.ReadByte();
            ExpirationValue = reader.ReadDouble();
            {
                var count = reader.ReadUShort();
                Effects = new ObjectEffect[count];
                for (var i = 0; i < count; i++)
                {
                    Effects[i] = ProtocolTypeManager.GetInstance<ObjectEffect>(reader.ReadShort());
                    Effects[i].Deserialize(reader);
                }
            }
        }
    }
}

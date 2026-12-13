namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementObjective
    {
        public const short Id  = 2341;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint ObjectId { get; set; }
        public ulong MaxValue { get; set; }

        public AchievementObjective(uint objectId, ulong maxValue)
        {
            this.ObjectId = objectId;
            this.MaxValue = maxValue;
        }

        public AchievementObjective() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectId);
            writer.WriteVarULong(MaxValue);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarUInt();
            MaxValue = reader.ReadVarULong();
        }

    }
}

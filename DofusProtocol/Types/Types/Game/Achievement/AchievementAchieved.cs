namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementAchieved
    {
        public const short Id  = 6607;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ushort ObjectId { get; set; }
        public ulong AchievedBy { get; set; }
        public uint AchievedPioneerRank { get; set; }

        public AchievementAchieved(ushort objectId, ulong achievedBy, uint achievedPioneerRank = 0)
        {
            this.ObjectId = objectId;
            this.AchievedBy = achievedBy;
            this.AchievedPioneerRank = achievedPioneerRank;
        }

        public AchievementAchieved() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(ObjectId);
            writer.WriteVarULong(AchievedBy);
            writer.WriteVarUInt(AchievedPioneerRank);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarUShort();
            AchievedBy = reader.ReadVarULong();
            AchievedPioneerRank = reader.ReadVarUInt();
        }

    }
}

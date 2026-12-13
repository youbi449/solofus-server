namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementPioneerRank
    {
        public const short Id = 6487;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int AchievementId { get; set; }
        public int PioneerRank { get; set; }

        public AchievementPioneerRank(int achievementId, int pioneerRank)
        {
            this.AchievementId = achievementId;
            this.PioneerRank = pioneerRank;
        }

        public AchievementPioneerRank() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(AchievementId);
            writer.WriteVarInt(PioneerRank);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            AchievementId = reader.ReadVarInt();
            PioneerRank = reader.ReadVarInt();
        }
    }
}

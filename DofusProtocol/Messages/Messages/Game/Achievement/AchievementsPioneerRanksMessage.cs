namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementsPioneerRanksMessage : Message
    {
        public const uint Id = 3443;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AchievementPioneerRank[] AchievementsPioneerRanks { get; set; }

        public AchievementsPioneerRanksMessage(AchievementPioneerRank[] achievementsPioneerRanks)
        {
            this.AchievementsPioneerRanks = achievementsPioneerRanks;
        }

        public AchievementsPioneerRanksMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(AchievementsPioneerRanks ?? new AchievementPioneerRank[0]).Length);
            foreach (var item in AchievementsPioneerRanks ?? new AchievementPioneerRank[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                AchievementsPioneerRanks = new AchievementPioneerRank[count];
                for (var i = 0; i < count; i++)
                {
                    AchievementsPioneerRanks[i] = new AchievementPioneerRank();
                    AchievementsPioneerRanks[i].Deserialize(reader);
                }
            }
        }
    }
}

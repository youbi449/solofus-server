namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementAlmostFinishedDetailedListMessage : Message
    {
        public const uint Id = 1205;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Achievement[] AlmostFinishedAchievements { get; set; }

        public AchievementAlmostFinishedDetailedListMessage(Achievement[] almostFinishedAchievements)
        {
            this.AlmostFinishedAchievements = almostFinishedAchievements;
        }

        public AchievementAlmostFinishedDetailedListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(AlmostFinishedAchievements ?? new Achievement[0]).Length);
            foreach (var item in AlmostFinishedAchievements ?? new Achievement[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                AlmostFinishedAchievements = new Achievement[count];
                for (var i = 0; i < count; i++)
                {
                    AlmostFinishedAchievements[i] = new Achievement();
                    AlmostFinishedAchievements[i].Deserialize(reader);
                }
            }
        }
    }
}

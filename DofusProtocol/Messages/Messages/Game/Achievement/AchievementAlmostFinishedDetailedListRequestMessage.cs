namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementAlmostFinishedDetailedListRequestMessage : Message
    {
        public const uint Id = 9909;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AchievementAlmostFinishedDetailedListRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

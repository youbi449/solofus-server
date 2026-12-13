namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AchievementsPioneerRanksRequestMessage : Message
    {
        public const uint Id = 518;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AchievementsPioneerRanksRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

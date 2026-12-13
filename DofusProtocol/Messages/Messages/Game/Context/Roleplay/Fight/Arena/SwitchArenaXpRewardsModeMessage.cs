namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SwitchArenaXpRewardsModeMessage : Message
    {
        public const uint Id = 4870;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool XpRewards { get; set; }

        public SwitchArenaXpRewardsModeMessage(bool xpRewards)
        {
            this.XpRewards = xpRewards;
        }

        public SwitchArenaXpRewardsModeMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(XpRewards);
        }

        public override void Deserialize(IDataReader reader)
        {
            XpRewards = reader.ReadBoolean();
        }
    }
}

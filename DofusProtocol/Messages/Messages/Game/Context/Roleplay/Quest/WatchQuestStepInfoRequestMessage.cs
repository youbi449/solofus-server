namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class WatchQuestStepInfoRequestMessage : QuestStepInfoRequestMessage
    {
        public new const uint Id = 4330;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }

        public WatchQuestStepInfoRequestMessage(long playerId)
        {
            this.PlayerId = playerId;
        }

        public WatchQuestStepInfoRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(PlayerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            PlayerId = reader.ReadVarLong();
        }
    }
}

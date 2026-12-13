namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class WatchQuestStepInfoMessage : QuestStepInfoMessage
    {
        public new const uint Id = 141;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }

        public WatchQuestStepInfoMessage(long playerId)
        {
            this.PlayerId = playerId;
        }

        public WatchQuestStepInfoMessage() { }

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

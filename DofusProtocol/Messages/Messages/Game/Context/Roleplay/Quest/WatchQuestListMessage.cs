namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class WatchQuestListMessage : QuestListMessage
    {
        public new const uint Id = 5644;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long PlayerId { get; set; }

        public WatchQuestListMessage(long playerId)
        {
            this.PlayerId = playerId;
        }

        public WatchQuestListMessage() { }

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

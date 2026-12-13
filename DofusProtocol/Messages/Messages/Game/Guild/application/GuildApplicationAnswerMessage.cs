namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildApplicationAnswerMessage : Message
    {
        public const uint Id = 3927;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Accepted { get; set; }
        public long PlayerId { get; set; }

        public GuildApplicationAnswerMessage(bool accepted, long playerId)
        {
            this.Accepted = accepted;
            this.PlayerId = playerId;
        }

        public GuildApplicationAnswerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Accepted);
            writer.WriteVarLong(PlayerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            Accepted = reader.ReadBoolean();
            PlayerId = reader.ReadVarLong();
        }
    }
}

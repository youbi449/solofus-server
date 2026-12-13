namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceListApplicationModifiedMessage : Message
    {
        public const uint Id = 3470;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialApplicationInformation Apply { get; set; }
        public byte State { get; set; }
        public long PlayerId { get; set; }

        public AllianceListApplicationModifiedMessage(SocialApplicationInformation apply, byte state, long playerId)
        {
            this.Apply = apply;
            this.State = state;
            this.PlayerId = playerId;
        }

        public AllianceListApplicationModifiedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Apply ?? new SocialApplicationInformation()).Serialize(writer);
            writer.WriteByte(State);
            writer.WriteVarLong(PlayerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            Apply = new SocialApplicationInformation();
            Apply.Deserialize(reader);
            State = reader.ReadByte();
            PlayerId = reader.ReadVarLong();
        }
    }
}

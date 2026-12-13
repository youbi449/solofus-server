namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberLeavingMessage : Message
    {
        public const uint Id = 626;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Kicked { get; set; }
        public long MemberId { get; set; }

        public AllianceMemberLeavingMessage(bool kicked, long memberId)
        {
            this.Kicked = kicked;
            this.MemberId = memberId;
        }

        public AllianceMemberLeavingMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Kicked);
            writer.WriteVarLong(MemberId);
        }

        public override void Deserialize(IDataReader reader)
        {
            Kicked = reader.ReadBoolean();
            MemberId = reader.ReadVarLong();
        }
    }
}

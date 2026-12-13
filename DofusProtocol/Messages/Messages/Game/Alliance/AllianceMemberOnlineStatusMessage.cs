namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberOnlineStatusMessage : Message
    {
        public const uint Id = 5529;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long MemberId { get; set; }
        public bool Online { get; set; }

        public AllianceMemberOnlineStatusMessage(long memberId, bool online)
        {
            this.MemberId = memberId;
            this.Online = online;
        }

        public AllianceMemberOnlineStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(MemberId);
            writer.WriteBoolean(Online);
        }

        public override void Deserialize(IDataReader reader)
        {
            MemberId = reader.ReadVarLong();
            Online = reader.ReadBoolean();
        }
    }
}

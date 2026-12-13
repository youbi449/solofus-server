namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildUpdateNoteMessage : Message
    {
        public const uint Id = 7051;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long MemberId { get; set; }
        public string Note { get; set; }

        public GuildUpdateNoteMessage(long memberId, string note)
        {
            this.MemberId = memberId;
            this.Note = note;
        }

        public GuildUpdateNoteMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(MemberId);
            writer.WriteUTF(Note ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            MemberId = reader.ReadVarLong();
            Note = reader.ReadUTF();
        }
    }
}

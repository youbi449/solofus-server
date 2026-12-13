namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildUpdateApplicationMessage : Message
    {
        public const uint Id = 7570;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string ApplyText { get; set; }
        public int GuildId { get; set; }

        public GuildUpdateApplicationMessage(string applyText, int guildId)
        {
            this.ApplyText = applyText;
            this.GuildId = guildId;
        }

        public GuildUpdateApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(ApplyText ?? "");
            writer.WriteVarInt(GuildId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ApplyText = reader.ReadUTF();
            GuildId = reader.ReadVarInt();
        }
    }
}

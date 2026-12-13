namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildSummaryMessage : PaginationAnswerAbstractMessage
    {
        public new const uint Id = 156;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildFactSheetInformations[] Guilds { get; set; }

        public GuildSummaryMessage(GuildFactSheetInformations[] guilds)
        {
            this.Guilds = guilds;
        }

        public GuildSummaryMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(Guilds ?? new GuildFactSheetInformations[0]).Length);
            foreach (var item in Guilds ?? new GuildFactSheetInformations[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Guilds = new GuildFactSheetInformations[count];
                for (var i = 0; i < count; i++)
                {
                    Guilds[i] = new GuildFactSheetInformations();
                    Guilds[i].Deserialize(reader);
                }
            }
        }
    }
}

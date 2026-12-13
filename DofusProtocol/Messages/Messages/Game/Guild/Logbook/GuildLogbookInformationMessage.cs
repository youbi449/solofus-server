namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildLogbookInformationMessage : Message
    {
        public const uint Id = 7376;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildLogbookEntryBasicInformation[] GlobalActivities { get; set; }
        public GuildLogbookEntryBasicInformation[] ChestActivities { get; set; }

        public GuildLogbookInformationMessage(GuildLogbookEntryBasicInformation[] globalActivities, GuildLogbookEntryBasicInformation[] chestActivities)
        {
            this.GlobalActivities = globalActivities;
            this.ChestActivities = chestActivities;
        }

        public GuildLogbookInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(GlobalActivities ?? new GuildLogbookEntryBasicInformation[0]).Length);
            foreach (var item in GlobalActivities ?? new GuildLogbookEntryBasicInformation[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
            writer.WriteShort((short)(ChestActivities ?? new GuildLogbookEntryBasicInformation[0]).Length);
            foreach (var item in ChestActivities ?? new GuildLogbookEntryBasicInformation[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                GlobalActivities = new GuildLogbookEntryBasicInformation[count];
                for (var i = 0; i < count; i++)
                {
                    GlobalActivities[i] = ProtocolTypeManager.GetInstance<GuildLogbookEntryBasicInformation>(reader.ReadShort());
                    GlobalActivities[i].Deserialize(reader);
                }
            }
            {
                var count = reader.ReadUShort();
                ChestActivities = new GuildLogbookEntryBasicInformation[count];
                for (var i = 0; i < count; i++)
                {
                    ChestActivities[i] = ProtocolTypeManager.GetInstance<GuildLogbookEntryBasicInformation>(reader.ReadShort());
                    ChestActivities[i].Deserialize(reader);
                }
            }
        }
    }
}

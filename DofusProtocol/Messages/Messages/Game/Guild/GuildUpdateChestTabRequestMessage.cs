namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildUpdateChestTabRequestMessage : Message
    {
        public const uint Id = 6464;
        public override uint MessageId
        {
            get { return Id; }
        }
        public UpdatedStorageTabInformation Tab { get; set; }

        public GuildUpdateChestTabRequestMessage(UpdatedStorageTabInformation tab)
        {
            this.Tab = tab;
        }

        public GuildUpdateChestTabRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Tab ?? new UpdatedStorageTabInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Tab = new UpdatedStorageTabInformation();
            Tab.Deserialize(reader);
        }
    }
}

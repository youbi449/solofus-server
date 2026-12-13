namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class MultiTabStorageMessage : Message
    {
        public const uint Id = 7356;
        public override uint MessageId
        {
            get { return Id; }
        }
        public StorageTabInformation[] Tabs { get; set; }

        public MultiTabStorageMessage(StorageTabInformation[] tabs)
        {
            this.Tabs = tabs;
        }

        public MultiTabStorageMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Tabs ?? new StorageTabInformation[0]).Length);
            foreach (var item in Tabs ?? new StorageTabInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Tabs = new StorageTabInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Tabs[i] = new StorageTabInformation();
                    Tabs[i].Deserialize(reader);
                }
            }
        }
    }
}

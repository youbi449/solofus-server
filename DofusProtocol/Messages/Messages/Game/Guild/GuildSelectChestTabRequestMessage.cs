namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildSelectChestTabRequestMessage : Message
    {
        public const uint Id = 7367;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int TabNumber { get; set; }

        public GuildSelectChestTabRequestMessage(int tabNumber)
        {
            this.TabNumber = tabNumber;
        }

        public GuildSelectChestTabRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(TabNumber);
        }

        public override void Deserialize(IDataReader reader)
        {
            TabNumber = reader.ReadVarInt();
        }
    }
}

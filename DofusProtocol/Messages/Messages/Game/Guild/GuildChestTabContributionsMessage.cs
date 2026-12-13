namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildChestTabContributionsMessage : Message
    {
        public const uint Id = 753;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Contribution[] Contributions { get; set; }

        public GuildChestTabContributionsMessage(Contribution[] contributions)
        {
            this.Contributions = contributions;
        }

        public GuildChestTabContributionsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Contributions ?? new Contribution[0]).Length);
            foreach (var item in Contributions ?? new Contribution[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Contributions = new Contribution[count];
                for (var i = 0; i < count; i++)
                {
                    Contributions[i] = new Contribution();
                    Contributions[i].Deserialize(reader);
                }
            }
        }
    }
}

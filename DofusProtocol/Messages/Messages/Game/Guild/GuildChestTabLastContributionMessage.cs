namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildChestTabLastContributionMessage : Message
    {
        public const uint Id = 683;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double LastContributionDate { get; set; }

        public GuildChestTabLastContributionMessage(double lastContributionDate)
        {
            this.LastContributionDate = lastContributionDate;
        }

        public GuildChestTabLastContributionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(LastContributionDate);
        }

        public override void Deserialize(IDataReader reader)
        {
            LastContributionDate = reader.ReadDouble();
        }
    }
}

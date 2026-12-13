namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildChestTabContributionMessage : Message
    {
        public const uint Id = 8050;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int TabNumber { get; set; }
        public long RequiredAmount { get; set; }
        public long CurrentAmount { get; set; }
        public double ChestContributionEnrollmentDelay { get; set; }
        public double ChestContributionDelay { get; set; }

        public GuildChestTabContributionMessage(int tabNumber, long requiredAmount, long currentAmount, double chestContributionEnrollmentDelay, double chestContributionDelay)
        {
            this.TabNumber = tabNumber;
            this.RequiredAmount = requiredAmount;
            this.CurrentAmount = currentAmount;
            this.ChestContributionEnrollmentDelay = chestContributionEnrollmentDelay;
            this.ChestContributionDelay = chestContributionDelay;
        }

        public GuildChestTabContributionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(TabNumber);
            writer.WriteVarLong(RequiredAmount);
            writer.WriteVarLong(CurrentAmount);
            writer.WriteDouble(ChestContributionEnrollmentDelay);
            writer.WriteDouble(ChestContributionDelay);
        }

        public override void Deserialize(IDataReader reader)
        {
            TabNumber = reader.ReadVarInt();
            RequiredAmount = reader.ReadVarLong();
            CurrentAmount = reader.ReadVarLong();
            ChestContributionEnrollmentDelay = reader.ReadDouble();
            ChestContributionDelay = reader.ReadDouble();
        }
    }
}

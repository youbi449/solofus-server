namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterAlignmentWarEffortProgressionMessage : Message
    {
        public const uint Id = 2916;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long AlignmentWarEffortDailyLimit { get; set; }
        public long AlignmentWarEffortDailyDonation { get; set; }
        public long AlignmentWarEffortPersonalDonation { get; set; }

        public CharacterAlignmentWarEffortProgressionMessage(long alignmentWarEffortDailyLimit, long alignmentWarEffortDailyDonation, long alignmentWarEffortPersonalDonation)
        {
            this.AlignmentWarEffortDailyLimit = alignmentWarEffortDailyLimit;
            this.AlignmentWarEffortDailyDonation = alignmentWarEffortDailyDonation;
            this.AlignmentWarEffortPersonalDonation = alignmentWarEffortPersonalDonation;
        }

        public CharacterAlignmentWarEffortProgressionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(AlignmentWarEffortDailyLimit);
            writer.WriteVarLong(AlignmentWarEffortDailyDonation);
            writer.WriteVarLong(AlignmentWarEffortPersonalDonation);
        }

        public override void Deserialize(IDataReader reader)
        {
            AlignmentWarEffortDailyLimit = reader.ReadVarLong();
            AlignmentWarEffortDailyDonation = reader.ReadVarLong();
            AlignmentWarEffortPersonalDonation = reader.ReadVarLong();
        }
    }
}

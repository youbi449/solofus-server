namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlignmentWarEffortDonateRequestMessage : Message
    {
        public const uint Id = 5431;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long Donation { get; set; }

        public AlignmentWarEffortDonateRequestMessage(long donation)
        {
            this.Donation = donation;
        }

        public AlignmentWarEffortDonateRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(Donation);
        }

        public override void Deserialize(IDataReader reader)
        {
            Donation = reader.ReadVarLong();
        }
    }
}

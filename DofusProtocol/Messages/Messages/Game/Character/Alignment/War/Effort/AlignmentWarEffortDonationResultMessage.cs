namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlignmentWarEffortDonationResultMessage : Message
    {
        public const uint Id = 1517;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Result { get; set; }

        public AlignmentWarEffortDonationResultMessage(byte result)
        {
            this.Result = result;
        }

        public AlignmentWarEffortDonationResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Result);
        }

        public override void Deserialize(IDataReader reader)
        {
            Result = reader.ReadByte();
        }
    }
}

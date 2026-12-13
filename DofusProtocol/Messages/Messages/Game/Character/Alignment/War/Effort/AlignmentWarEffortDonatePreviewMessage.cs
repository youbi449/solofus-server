namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlignmentWarEffortDonatePreviewMessage : Message
    {
        public const uint Id = 7642;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double Xp { get; set; }

        public AlignmentWarEffortDonatePreviewMessage(double xp)
        {
            this.Xp = xp;
        }

        public AlignmentWarEffortDonatePreviewMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(Xp);
        }

        public override void Deserialize(IDataReader reader)
        {
            Xp = reader.ReadDouble();
        }
    }
}

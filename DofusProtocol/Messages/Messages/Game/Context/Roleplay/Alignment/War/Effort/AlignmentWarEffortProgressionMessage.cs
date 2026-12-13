namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlignmentWarEffortProgressionMessage : Message
    {
        public const uint Id = 2045;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AlignmentWarEffortInformation[] EffortProgressions { get; set; }

        public AlignmentWarEffortProgressionMessage(AlignmentWarEffortInformation[] effortProgressions)
        {
            this.EffortProgressions = effortProgressions;
        }

        public AlignmentWarEffortProgressionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(EffortProgressions ?? new AlignmentWarEffortInformation[0]).Length);
            foreach (var item in EffortProgressions ?? new AlignmentWarEffortInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                EffortProgressions = new AlignmentWarEffortInformation[count];
                for (var i = 0; i < count; i++)
                {
                    EffortProgressions[i] = new AlignmentWarEffortInformation();
                    EffortProgressions[i].Deserialize(reader);
                }
            }
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceSummaryMessage : PaginationAnswerAbstractMessage
    {
        public new const uint Id = 2436;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceFactSheetInformation[] Alliances { get; set; }

        public AllianceSummaryMessage(AllianceFactSheetInformation[] alliances)
        {
            this.Alliances = alliances;
        }

        public AllianceSummaryMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(Alliances ?? new AllianceFactSheetInformation[0]).Length);
            foreach (var item in Alliances ?? new AllianceFactSheetInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Alliances = new AllianceFactSheetInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Alliances[i] = new AllianceFactSheetInformation();
                    Alliances[i].Deserialize(reader);
                }
            }
        }
    }
}

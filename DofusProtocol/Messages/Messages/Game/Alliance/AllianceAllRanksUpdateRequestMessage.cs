namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceAllRanksUpdateRequestMessage : Message
    {
        public const uint Id = 1620;
        public override uint MessageId
        {
            get { return Id; }
        }
        public RankInformation[] Ranks { get; set; }

        public AllianceAllRanksUpdateRequestMessage(RankInformation[] ranks)
        {
            this.Ranks = ranks;
        }

        public AllianceAllRanksUpdateRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Ranks ?? new RankInformation[0]).Length);
            foreach (var item in Ranks ?? new RankInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Ranks = new RankInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Ranks[i] = new RankInformation();
                    Ranks[i].Deserialize(reader);
                }
            }
        }
    }
}

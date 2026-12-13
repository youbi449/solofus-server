namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlterationsMessage : Message
    {
        public const uint Id = 7721;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AlterationInfo[] Alterations { get; set; }

        public AlterationsMessage(AlterationInfo[] alterations)
        {
            this.Alterations = alterations;
        }

        public AlterationsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Alterations ?? new AlterationInfo[0]).Length);
            foreach (var item in Alterations ?? new AlterationInfo[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Alterations = new AlterationInfo[count];
                for (var i = 0; i < count; i++)
                {
                    Alterations[i] = new AlterationInfo();
                    Alterations[i].Deserialize(reader);
                }
            }
        }
    }
}

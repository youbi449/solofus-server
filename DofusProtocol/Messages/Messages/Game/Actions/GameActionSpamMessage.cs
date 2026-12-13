namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionSpamMessage : Message
    {
        public const uint Id = 9805;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short[] Cells { get; set; }

        public GameActionSpamMessage(short[] cells)
        {
            this.Cells = cells;
        }

        public GameActionSpamMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Cells ?? new short[0]).Length);
            foreach (var item in Cells ?? new short[0])
            {
                writer.WriteShort(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Cells = new short[count];
                for (var i = 0; i < count; i++)
                {
                    Cells[i] = reader.ReadShort();
                }
            }
        }
    }
}

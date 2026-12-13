namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellDeleteMessage : Message
    {
        public const uint Id = 4353;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Reason { get; set; }
        public int[] Spells { get; set; }

        public ForgettableSpellDeleteMessage(byte reason, int[] spells)
        {
            this.Reason = reason;
            this.Spells = spells;
        }

        public ForgettableSpellDeleteMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Reason);
            writer.WriteShort((short)(Spells ?? new int[0]).Length);
            foreach (var item in Spells ?? new int[0])
            {
                writer.WriteInt(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Reason = reader.ReadByte();
            {
                var count = reader.ReadUShort();
                Spells = new int[count];
                for (var i = 0; i < count; i++)
                {
                    Spells[i] = reader.ReadInt();
                }
            }
        }
    }
}

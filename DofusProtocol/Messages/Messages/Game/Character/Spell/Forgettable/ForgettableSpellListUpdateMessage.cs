namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellListUpdateMessage : Message
    {
        public const uint Id = 6155;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Action { get; set; }
        public ForgettableSpellItem[] Spells { get; set; }

        public ForgettableSpellListUpdateMessage(byte action, ForgettableSpellItem[] spells)
        {
            this.Action = action;
            this.Spells = spells;
        }

        public ForgettableSpellListUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Action);
            writer.WriteShort((short)(Spells ?? new ForgettableSpellItem[0]).Length);
            foreach (var item in Spells ?? new ForgettableSpellItem[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Action = reader.ReadByte();
            {
                var count = reader.ReadUShort();
                Spells = new ForgettableSpellItem[count];
                for (var i = 0; i < count; i++)
                {
                    Spells[i] = new ForgettableSpellItem();
                    Spells[i].Deserialize(reader);
                }
            }
        }
    }
}

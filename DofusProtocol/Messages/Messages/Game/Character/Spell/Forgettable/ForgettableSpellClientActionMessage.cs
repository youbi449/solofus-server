namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellClientActionMessage : Message
    {
        public const uint Id = 5459;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int SpellId { get; set; }
        public byte Action { get; set; }

        public ForgettableSpellClientActionMessage(int spellId, byte action)
        {
            this.SpellId = spellId;
            this.Action = action;
        }

        public ForgettableSpellClientActionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(SpellId);
            writer.WriteByte(Action);
        }

        public override void Deserialize(IDataReader reader)
        {
            SpellId = reader.ReadInt();
            Action = reader.ReadByte();
        }
    }
}

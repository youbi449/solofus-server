namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorOrderedSpell
    {
        public const short Id = 3173;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint SpellId { get; set; }
        public byte Slot { get; set; }

        public TaxCollectorOrderedSpell() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt((int)SpellId);
            writer.WriteByte(Slot);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SpellId = (uint)reader.ReadVarInt();
            Slot = reader.ReadByte();
        }
    }
}

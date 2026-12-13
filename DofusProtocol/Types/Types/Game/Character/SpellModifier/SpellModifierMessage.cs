namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class SpellModifierMessage
    {
        public const short Id = 2892;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ushort SpellId { get; set; }
        public sbyte ActionType { get; set; }
        public sbyte ModifierType { get; set; }
        public int Context { get; set; }
        public int Equipment { get; set; }

        public SpellModifierMessage(ushort spellId, sbyte actionType, sbyte modifierType, int context, int equipment)
        {
            SpellId = spellId;
            ActionType = actionType;
            ModifierType = modifierType;
            Context = context;
            Equipment = equipment;
        }

        public SpellModifierMessage() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(SpellId);
            writer.WriteByte((byte)ActionType);
            writer.WriteByte((byte)ModifierType);
            writer.WriteInt(Context);
            writer.WriteInt(Equipment);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SpellId = reader.ReadVarUShort();
            ActionType = (sbyte)reader.ReadByte();
            ModifierType = (sbyte)reader.ReadByte();
            Context = reader.ReadInt();
            Equipment = reader.ReadInt();
        }
    }
}

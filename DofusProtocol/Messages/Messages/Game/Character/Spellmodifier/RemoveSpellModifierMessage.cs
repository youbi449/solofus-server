namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RemoveSpellModifierMessage : Message
    {
        public const uint Id = 194;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double ActorId { get; set; }
        public byte ActionType { get; set; }
        public byte ModifierType { get; set; }
        public short SpellId { get; set; }

        public RemoveSpellModifierMessage(double actorId, byte actionType, byte modifierType, short spellId)
        {
            this.ActorId = actorId;
            this.ActionType = actionType;
            this.ModifierType = modifierType;
            this.SpellId = spellId;
        }

        public RemoveSpellModifierMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(ActorId);
            writer.WriteByte(ActionType);
            writer.WriteByte(ModifierType);
            writer.WriteVarShort(SpellId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActorId = reader.ReadDouble();
            ActionType = reader.ReadByte();
            ModifierType = reader.ReadByte();
            SpellId = reader.ReadVarShort();
        }
    }
}

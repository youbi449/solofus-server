namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellEquipmentSlotsMessage : Message
    {
        public const uint Id = 41;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short Quantity { get; set; }

        public ForgettableSpellEquipmentSlotsMessage(short quantity)
        {
            this.Quantity = quantity;
        }

        public ForgettableSpellEquipmentSlotsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(Quantity);
        }

        public override void Deserialize(IDataReader reader)
        {
            Quantity = reader.ReadVarShort();
        }
    }
}

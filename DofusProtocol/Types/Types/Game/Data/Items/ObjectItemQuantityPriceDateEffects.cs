namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class ObjectItemQuantityPriceDateEffects : ObjectItemGenericQuantity
    {
        public new const short Id = 3552;
        public override short TypeId
        {
            get { return Id; }
        }
        public ulong Price { get; set; }
        public ObjectEffects Effects { get; set; }
        public int Date { get; set; }

        public ObjectItemQuantityPriceDateEffects(uint objectGID, uint quantity, ulong price, ObjectEffects effects, int date)
        {
            this.ObjectGID = objectGID;
            this.Quantity = quantity;
            this.Price = price;
            this.Effects = effects ?? new ObjectEffects();
            this.Date = date;
        }

        public ObjectItemQuantityPriceDateEffects()
        {
            this.Effects = new ObjectEffects();
        }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarULong(Price);
            if (Effects == null)
                Effects = new ObjectEffects();
            Effects.Serialize(writer);
            writer.WriteInt(Date);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Price = reader.ReadVarULong();
            Effects = new ObjectEffects();
            Effects.Deserialize(reader);
            Date = reader.ReadInt();
        }
    }
}

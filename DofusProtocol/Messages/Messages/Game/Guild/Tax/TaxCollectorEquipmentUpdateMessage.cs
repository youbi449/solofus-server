namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorEquipmentUpdateMessage : Message
    {
        public const uint Id = 2451;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double UniqueId { get; set; }
        public ObjectItem @Object { get; set; }
        public bool Added { get; set; }
        public CharacterCharacteristics Characteristics { get; set; }

        public TaxCollectorEquipmentUpdateMessage(double uniqueId, ObjectItem value, bool added, CharacterCharacteristics characteristics)
        {
            this.UniqueId = uniqueId;
            this.@Object = value;
            this.Added = added;
            this.Characteristics = characteristics;
        }

        public TaxCollectorEquipmentUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(UniqueId);
            (@Object ?? new ObjectItem()).Serialize(writer);
            writer.WriteBoolean(Added);
            (Characteristics ?? new CharacterCharacteristics()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            UniqueId = reader.ReadDouble();
            @Object = new ObjectItem();
            @Object.Deserialize(reader);
            Added = reader.ReadBoolean();
            Characteristics = new CharacterCharacteristics();
            Characteristics.Deserialize(reader);
        }
    }
}

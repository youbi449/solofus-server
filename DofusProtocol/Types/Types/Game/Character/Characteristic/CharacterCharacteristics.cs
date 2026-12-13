namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCharacteristics
    {
        public const short Id = 294;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public CharacterCharacteristic[] Characteristics { get; set; }

        public CharacterCharacteristics(CharacterCharacteristic[] characteristics)
        {
            Characteristics = characteristics ?? new CharacterCharacteristic[0];
        }

        public CharacterCharacteristics()
        {
            Characteristics = new CharacterCharacteristic[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Characteristics.Length);
            for (var i = 0; i < Characteristics.Length; i++)
            {
                writer.WriteShort(Characteristics[i].TypeId);
                Characteristics[i].Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            Characteristics = new CharacterCharacteristic[count];
            for (var i = 0; i < count; i++)
            {
                var item = ProtocolTypeManager.GetInstance<CharacterCharacteristic>(reader.ReadShort());
                item.Deserialize(reader);
                Characteristics[i] = item;
            }
        }
    }
}

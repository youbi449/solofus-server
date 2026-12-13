namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCharacteristic
    {
        public const short Id = 6701;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int CharacteristicId { get; set; }

        public CharacterCharacteristic(int characteristicId)
        {
            CharacteristicId = characteristicId;
        }

        public CharacterCharacteristic() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)CharacteristicId);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            CharacteristicId = reader.ReadShort();
        }
    }
}

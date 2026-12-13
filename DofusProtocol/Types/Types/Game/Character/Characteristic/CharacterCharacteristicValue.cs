namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCharacteristicValue : CharacterCharacteristic
    {
        public new const short Id = 3951;
        public override short TypeId
        {
            get { return Id; }
        }
        public int Total { get; set; }

        public CharacterCharacteristicValue(int characteristicId, int total)
            : base(characteristicId)
        {
            Total = total;
        }

        public CharacterCharacteristicValue() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteInt(Total);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Total = reader.ReadInt();
        }
    }
}

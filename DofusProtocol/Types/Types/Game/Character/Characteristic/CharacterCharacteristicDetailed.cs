namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCharacteristicDetailed : CharacterCharacteristic
    {
        public new const short Id = 901;
        public override short TypeId
        {
            get { return Id; }
        }
        public int Base { get; set; }
        public int Additional { get; set; }
        public int ObjectsAndMountBonus { get; set; }
        public int AlignGiftBonus { get; set; }
        public int ContextModif { get; set; }

        public CharacterCharacteristicDetailed(int characteristicId, int @base, int additional, int objectsAndMountBonus, int alignGiftBonus, int contextModif)
            : base(characteristicId)
        {
            Base = @base;
            Additional = additional;
            ObjectsAndMountBonus = objectsAndMountBonus;
            AlignGiftBonus = alignGiftBonus;
            ContextModif = contextModif;
        }

        public CharacterCharacteristicDetailed() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(Base);
            writer.WriteVarInt(Additional);
            writer.WriteVarInt(ObjectsAndMountBonus);
            writer.WriteVarInt(AlignGiftBonus);
            writer.WriteVarInt(ContextModif);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Base = reader.ReadVarInt();
            Additional = reader.ReadVarInt();
            ObjectsAndMountBonus = reader.ReadVarInt();
            AlignGiftBonus = reader.ReadVarInt();
            ContextModif = reader.ReadVarInt();
        }
    }
}

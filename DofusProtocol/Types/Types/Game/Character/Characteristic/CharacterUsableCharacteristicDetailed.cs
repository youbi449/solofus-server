namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterUsableCharacteristicDetailed : CharacterCharacteristicDetailed
    {
        public new const short Id = 1943;
        public override short TypeId
        {
            get { return Id; }
        }
        public uint Used { get; set; }

        public CharacterUsableCharacteristicDetailed(int characteristicId, int @base, int additional, int objectsAndMountBonus, int alignGiftBonus, int contextModif, uint used)
            : base(characteristicId, @base, additional, objectsAndMountBonus, alignGiftBonus, contextModif)
        {
            Used = used;
        }

        public CharacterUsableCharacteristicDetailed() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt((int)Used);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Used = reader.ReadVarUInt();
        }
    }
}

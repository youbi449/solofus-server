namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SpawnCharacterInformation : SpawnInformation
    {
        public new const short Id = 3409;
        public override short TypeId
        {
            get { return Id; }
        }
        public string Name { get; set; }
        public short Level { get; set; }

        public SpawnCharacterInformation(string name, short level)
        {
            this.Name = name;
            this.Level = level;
        }

        public SpawnCharacterInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteUTF(Name ?? "");
            writer.WriteVarShort(Level);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Name = reader.ReadUTF();
            Level = reader.ReadVarShort();
        }
    }
}

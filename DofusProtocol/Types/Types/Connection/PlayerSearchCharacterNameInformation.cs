namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class PlayerSearchCharacterNameInformation : AbstractPlayerSearchInformation
    {
        public new const short Id = 3022;
        public override short TypeId
        {
            get { return Id; }
        }
        public string Name { get; set; }

        public PlayerSearchCharacterNameInformation(string name)
        {
            Name = name ?? "";
        }

        public PlayerSearchCharacterNameInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteUTF(Name ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Name = reader.ReadUTF();
        }

        public override string GetSearchName()
        {
            return Name;
        }
    }
}

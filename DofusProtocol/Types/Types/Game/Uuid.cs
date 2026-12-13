namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class Uuid
    {
        public const short Id = 8662;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public string UuidString { get; set; }

        public Uuid(string uuidString)
        {
            this.UuidString = uuidString;
        }

        public Uuid() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(UuidString ?? "");
        }

        public virtual void Deserialize(IDataReader reader)
        {
            UuidString = reader.ReadUTF();
        }
    }
}

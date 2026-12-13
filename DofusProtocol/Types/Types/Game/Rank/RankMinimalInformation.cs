namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RankMinimalInformation
    {
        public const short Id = 1831;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int ObjectId { get; set; }
        public string Name { get; set; }

        public RankMinimalInformation(int objectId, string name)
        {
            this.ObjectId = objectId;
            this.Name = name;
        }

        public RankMinimalInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ObjectId);
            writer.WriteUTF(Name ?? "");
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarInt();
            Name = reader.ReadUTF();
        }
    }
}

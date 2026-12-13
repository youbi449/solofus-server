namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class UpdatedStorageTabInformation
    {
        public const short Id = 570;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public string Name { get; set; }
        public int TabNumber { get; set; }
        public int Picto { get; set; }
        public int[] DropTypeLimitation { get; set; }

        public UpdatedStorageTabInformation(string name, int tabNumber, int picto, int[] dropTypeLimitation)
        {
            this.Name = name;
            this.TabNumber = tabNumber;
            this.Picto = picto;
            this.DropTypeLimitation = dropTypeLimitation;
        }

        public UpdatedStorageTabInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Name ?? "");
            writer.WriteVarInt(TabNumber);
            writer.WriteVarInt(Picto);
            writer.WriteShort((short)(DropTypeLimitation ?? new int[0]).Length);
            foreach (var item in DropTypeLimitation ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Name = reader.ReadUTF();
            TabNumber = reader.ReadVarInt();
            Picto = reader.ReadVarInt();
            {
                var count = reader.ReadUShort();
                DropTypeLimitation = new int[count];
                for (var i = 0; i < count; i++)
                {
                    DropTypeLimitation[i] = reader.ReadVarInt();
                }
            }
        }
    }
}

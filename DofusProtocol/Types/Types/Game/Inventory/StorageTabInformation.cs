namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StorageTabInformation
    {
        public const short Id = 8947;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public string Name { get; set; }
        public int TabNumber { get; set; }
        public int Picto { get; set; }
        public int OpenRight { get; set; }
        public int DropRight { get; set; }
        public int TakeRight { get; set; }
        public int[] DropTypeLimitation { get; set; }

        public StorageTabInformation(string name, int tabNumber, int picto, int openRight, int dropRight, int takeRight, int[] dropTypeLimitation)
        {
            this.Name = name;
            this.TabNumber = tabNumber;
            this.Picto = picto;
            this.OpenRight = openRight;
            this.DropRight = dropRight;
            this.TakeRight = takeRight;
            this.DropTypeLimitation = dropTypeLimitation;
        }

        public StorageTabInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Name ?? "");
            writer.WriteVarInt(TabNumber);
            writer.WriteVarInt(Picto);
            writer.WriteVarInt(OpenRight);
            writer.WriteVarInt(DropRight);
            writer.WriteVarInt(TakeRight);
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
            OpenRight = reader.ReadVarInt();
            DropRight = reader.ReadVarInt();
            TakeRight = reader.ReadVarInt();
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

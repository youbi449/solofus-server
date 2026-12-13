namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RecycledItem
    {
        public const short Id  = 2736;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint ObjectId { get; set; }
        public uint Qty { get; set; }

        public RecycledItem(uint objectId, uint qty)
        {
            this.ObjectId = objectId;
            this.Qty = qty;
        }

        public RecycledItem() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectId);
            writer.WriteUInt(Qty);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectId = reader.ReadVarUInt();
            Qty = reader.ReadUInt();
        }

    }
}

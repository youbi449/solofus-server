namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ItemForPreset
    {
        public const short Id  = 5291;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public short Position { get; set; }
        public uint ObjGid { get; set; }
        public uint ObjUid { get; set; }

        public ItemForPreset(short position, uint objGid, uint objUid)
        {
            this.Position = position;
            this.ObjGid = objGid;
            this.ObjUid = objUid;
        }

        public ItemForPreset() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteShort(Position);
            writer.WriteVarUInt(ObjGid);
            writer.WriteVarUInt(ObjUid);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Position = reader.ReadShort();
            ObjGid = reader.ReadVarUInt();
            ObjUid = reader.ReadVarUInt();
        }

    }
}

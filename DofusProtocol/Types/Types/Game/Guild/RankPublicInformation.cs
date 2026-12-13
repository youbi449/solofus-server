namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RankPublicInformation : RankMinimalInformation
    {
        public new const short Id = 5787;
        public override short TypeId
        {
            get { return Id; }
        }
        public int Order { get; set; }
        public int GfxId { get; set; }

        public RankPublicInformation(int order, int gfxId)
        {
            this.Order = order;
            this.GfxId = gfxId;
        }

        public RankPublicInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(Order);
            writer.WriteVarInt(GfxId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Order = reader.ReadVarInt();
            GfxId = reader.ReadVarInt();
        }
    }
}

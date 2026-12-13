namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RankInformation : RankMinimalInformation
    {
        public new const short Id = 3538;
        public override short TypeId
        {
            get { return Id; }
        }
        public int Order { get; set; }
        public int GfxId { get; set; }
        public bool Modifiable { get; set; }
        public int[] Rights { get; set; }

        public RankInformation(int order, int gfxId, bool modifiable, int[] rights)
        {
            this.Order = order;
            this.GfxId = gfxId;
            this.Modifiable = modifiable;
            this.Rights = rights;
        }

        public RankInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(Order);
            writer.WriteVarInt(GfxId);
            writer.WriteBoolean(Modifiable);
            writer.WriteShort((short)(Rights ?? new int[0]).Length);
            foreach (var item in Rights ?? new int[0])
            {
                writer.WriteVarInt(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Order = reader.ReadVarInt();
            GfxId = reader.ReadVarInt();
            Modifiable = reader.ReadBoolean();
            {
                var count = reader.ReadUShort();
                Rights = new int[count];
                for (var i = 0; i < count; i++)
                {
                    Rights[i] = reader.ReadVarInt();
                }
            }
        }
    }
}

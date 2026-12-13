namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRankCreateRequestMessage : Message
    {
        public const uint Id = 9486;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int ParentRankId { get; set; }
        public int GfxId { get; set; }
        public string Name { get; set; }

        public AllianceRankCreateRequestMessage(int parentRankId, int gfxId, string name)
        {
            this.ParentRankId = parentRankId;
            this.GfxId = gfxId;
            this.Name = name;
        }

        public AllianceRankCreateRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarInt(ParentRankId);
            writer.WriteVarInt(GfxId);
            writer.WriteUTF(Name ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            ParentRankId = reader.ReadVarInt();
            GfxId = reader.ReadVarInt();
            Name = reader.ReadUTF();
        }
    }
}

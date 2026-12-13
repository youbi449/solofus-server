namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HumanOptionEmote : HumanOption
    {
        public new const short Id = 7646;
        public override short TypeId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }
        public double EmoteStartTime { get; set; }

        public HumanOptionEmote(ushort emoteId, double emoteStartTime)
        {
            this.EmoteId = emoteId;
            this.EmoteStartTime = emoteStartTime;
        }

        public HumanOptionEmote() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)EmoteId);
            writer.WriteDouble(EmoteStartTime);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            EmoteId = reader.ReadUShort();
            EmoteStartTime = reader.ReadDouble();
        }

    }
}

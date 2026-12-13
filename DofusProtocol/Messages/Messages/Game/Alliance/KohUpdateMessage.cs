namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class KohUpdateMessage : Message
    {
        public const uint Id = 1036;
        public override uint MessageId
        {
            get { return Id; }
        }
        public KohAllianceInfo[] KohAllianceInfo { get; set; }
        public int StartingAvaTimestamp { get; set; }
        public double NextTickTime { get; set; }

        public KohUpdateMessage(KohAllianceInfo[] kohAllianceInfo, int startingAvaTimestamp, double nextTickTime)
        {
            this.KohAllianceInfo = kohAllianceInfo;
            this.StartingAvaTimestamp = startingAvaTimestamp;
            this.NextTickTime = nextTickTime;
        }

        public KohUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)KohAllianceInfo.Count());
            for (var index = 0; index < KohAllianceInfo.Count(); index++)
            {
                KohAllianceInfo[index].Serialize(writer);
            }
            writer.WriteInt(StartingAvaTimestamp);
            writer.WriteDouble(NextTickTime);
        }

        public override void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            KohAllianceInfo = new KohAllianceInfo[count];
            for (var index = 0; index < count; index++)
            {
                KohAllianceInfo[index] = new KohAllianceInfo();
                KohAllianceInfo[index].Deserialize(reader);
            }
            StartingAvaTimestamp = reader.ReadInt();
            NextTickTime = reader.ReadDouble();
        }

    }
}

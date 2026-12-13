namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ListMapNpcsQuestStatusUpdateMessage : Message
    {
        public const uint Id = 5023;
        public override uint MessageId
        {
            get { return Id; }
        }
        public MapNpcQuestInfo[] MapInfo { get; set; }

        public ListMapNpcsQuestStatusUpdateMessage(MapNpcQuestInfo[] mapInfo)
        {
            this.MapInfo = mapInfo ?? new MapNpcQuestInfo[0];
        }

        public ListMapNpcsQuestStatusUpdateMessage()
        {
            MapInfo = new MapNpcQuestInfo[0];
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)MapInfo.Count());
            for (var i = 0; i < MapInfo.Count(); i++)
            {
                MapInfo[i].Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            MapInfo = new MapNpcQuestInfo[count];
            for (var i = 0; i < count; i++)
            {
                var info = new MapNpcQuestInfo();
                info.Deserialize(reader);
                MapInfo[i] = info;
            }
        }
    }
}

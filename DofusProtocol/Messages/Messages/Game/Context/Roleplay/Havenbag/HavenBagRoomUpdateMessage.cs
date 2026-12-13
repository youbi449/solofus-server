namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HavenBagRoomUpdateMessage : Message
    {
        public const uint Id = 5461;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Action { get; set; }
        public HavenBagRoomPreviewInformation[] RoomsPreview { get; set; }

        public HavenBagRoomUpdateMessage(byte action, HavenBagRoomPreviewInformation[] roomsPreview)
        {
            this.Action = action;
            this.RoomsPreview = roomsPreview;
        }

        public HavenBagRoomUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Action);
            writer.WriteShort((short)(RoomsPreview ?? new HavenBagRoomPreviewInformation[0]).Length);
            foreach (var item in RoomsPreview ?? new HavenBagRoomPreviewInformation[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Action = reader.ReadByte();
            {
                var count = reader.ReadUShort();
                RoomsPreview = new HavenBagRoomPreviewInformation[count];
                for (var i = 0; i < count; i++)
                {
                    RoomsPreview[i] = new HavenBagRoomPreviewInformation();
                    RoomsPreview[i].Deserialize(reader);
                }
            }
        }
    }
}

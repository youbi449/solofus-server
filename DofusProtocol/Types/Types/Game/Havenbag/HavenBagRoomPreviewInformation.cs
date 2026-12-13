namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HavenBagRoomPreviewInformation
    {
        public const short Id = 8049;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public byte RoomId { get; set; }
        public byte ThemeId { get; set; }

        public HavenBagRoomPreviewInformation(byte roomId, byte themeId)
        {
            this.RoomId = roomId;
            this.ThemeId = themeId;
        }

        public HavenBagRoomPreviewInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteByte(RoomId);
            writer.WriteByte(ThemeId);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            RoomId = reader.ReadByte();
            ThemeId = reader.ReadByte();
        }
    }
}

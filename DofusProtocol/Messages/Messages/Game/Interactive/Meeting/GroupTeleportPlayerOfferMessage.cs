namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GroupTeleportPlayerOfferMessage : Message
    {
        public const uint Id = 3076;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double MapId { get; set; }
        public short WorldX { get; set; }
        public short WorldY { get; set; }
        public int TimeLeft { get; set; }
        public long RequesterId { get; set; }
        public string RequesterName { get; set; }

        public GroupTeleportPlayerOfferMessage(double mapId, short worldX, short worldY, int timeLeft, long requesterId, string requesterName)
        {
            this.MapId = mapId;
            this.WorldX = worldX;
            this.WorldY = worldY;
            this.TimeLeft = timeLeft;
            this.RequesterId = requesterId;
            this.RequesterName = requesterName;
        }

        public GroupTeleportPlayerOfferMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(MapId);
            writer.WriteShort(WorldX);
            writer.WriteShort(WorldY);
            writer.WriteVarInt(TimeLeft);
            writer.WriteVarLong(RequesterId);
            writer.WriteUTF(RequesterName ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            MapId = reader.ReadDouble();
            WorldX = reader.ReadShort();
            WorldY = reader.ReadShort();
            TimeLeft = reader.ReadVarInt();
            RequesterId = reader.ReadVarLong();
            RequesterName = reader.ReadUTF();
        }
    }
}

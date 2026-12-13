namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TeleportPlayerOfferMessage : Message
    {
        public const uint Id = 9777;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double MapId { get; set; }
        public string Message { get; set; }
        public int TimeLeft { get; set; }
        public long RequesterId { get; set; }

        public TeleportPlayerOfferMessage(double mapId, string message, int timeLeft, long requesterId)
        {
            this.MapId = mapId;
            this.Message = message;
            this.TimeLeft = timeLeft;
            this.RequesterId = requesterId;
        }

        public TeleportPlayerOfferMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(MapId);
            writer.WriteUTF(Message ?? "");
            writer.WriteVarInt(TimeLeft);
            writer.WriteVarLong(RequesterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            MapId = reader.ReadDouble();
            Message = reader.ReadUTF();
            TimeLeft = reader.ReadVarInt();
            RequesterId = reader.ReadVarLong();
        }
    }
}

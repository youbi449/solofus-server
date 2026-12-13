namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TeleportPlayerCloseMessage : Message
    {
        public const uint Id = 4378;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double MapId { get; set; }
        public long RequesterId { get; set; }

        public TeleportPlayerCloseMessage(double mapId, long requesterId)
        {
            this.MapId = mapId;
            this.RequesterId = requesterId;
        }

        public TeleportPlayerCloseMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(MapId);
            writer.WriteVarLong(RequesterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            MapId = reader.ReadDouble();
            RequesterId = reader.ReadVarLong();
        }
    }
}

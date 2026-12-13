namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GroupTeleportPlayerCloseMessage : Message
    {
        public const uint Id = 2716;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double MapId { get; set; }
        public long RequesterId { get; set; }

        public GroupTeleportPlayerCloseMessage(double mapId, long requesterId)
        {
            this.MapId = mapId;
            this.RequesterId = requesterId;
        }

        public GroupTeleportPlayerCloseMessage() { }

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

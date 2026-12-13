namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BreachRoomUnlockRequestMessage : Message
    {
        public const uint Id = 5483;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte RoomId { get; set; }

        public BreachRoomUnlockRequestMessage(byte roomId)
        {
            this.RoomId = roomId;
        }

        public BreachRoomUnlockRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(RoomId);
        }

        public override void Deserialize(IDataReader reader)
        {
            RoomId = reader.ReadByte();
        }
    }
}

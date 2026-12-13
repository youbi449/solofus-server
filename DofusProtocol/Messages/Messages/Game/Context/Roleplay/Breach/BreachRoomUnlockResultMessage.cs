namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BreachRoomUnlockResultMessage : Message
    {
        public const uint Id = 7028;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte RoomId { get; set; }
        public byte Result { get; set; }

        public BreachRoomUnlockResultMessage(byte roomId, byte result)
        {
            this.RoomId = roomId;
            this.Result = result;
        }

        public BreachRoomUnlockResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(RoomId);
            writer.WriteByte(Result);
        }

        public override void Deserialize(IDataReader reader)
        {
            RoomId = reader.ReadByte();
            Result = reader.ReadByte();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class LoginQueueStatusMessage : Message
    {
        // Dofus 2.73 protocol id (was 10 in 2.51)
        public const uint Id = 3098;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort Position { get; set; }
        public ushort Total { get; set; }

        public LoginQueueStatusMessage(ushort position, ushort total)
        {
            this.Position = position;
            this.Total = total;
        }

        public LoginQueueStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Position);
            writer.WriteShort((short)Total);
        }

        public override void Deserialize(IDataReader reader)
        {
            Position = (ushort)reader.ReadShort();
            Total = (ushort)reader.ReadShort();
        }

    }
}

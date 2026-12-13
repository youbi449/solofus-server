namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class DebugInClientMessage : Message
    {
        public const uint Id = 6256;

        protected sbyte level;
        protected string message;

        public override uint MessageId
        {
            get { return Id; }
        }

        public sbyte Level
        {
            get { return level; }
            set { level = value; }
        }

        public string Message
        {
            get { return message; }
            set { message = value; }
        }

        public DebugInClientMessage(sbyte level, string message)
        {
            this.level = level;
            this.message = message;
        }

        public DebugInClientMessage()
        {
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteSByte(level);
            writer.WriteUTF(message);
        }

        public override void Deserialize(IDataReader reader)
        {
            level = reader.ReadSByte();
            message = reader.ReadUTF();
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ConsoleEndMessage : Message
    {
        public const uint Id = 9802;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Uuid ConsoleUuid { get; set; }
        public bool IsSuccess { get; set; }

        public ConsoleEndMessage(Uuid consoleUuid, bool isSuccess)
        {
            this.ConsoleUuid = consoleUuid;
            this.IsSuccess = isSuccess;
        }

        public ConsoleEndMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (ConsoleUuid ?? new Uuid()).Serialize(writer);
            writer.WriteBoolean(IsSuccess);
        }

        public override void Deserialize(IDataReader reader)
        {
            ConsoleUuid = new Uuid();
            ConsoleUuid.Deserialize(reader);
            IsSuccess = reader.ReadBoolean();
        }
    }
}

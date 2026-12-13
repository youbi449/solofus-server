namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildModificationResultMessage : Message
    {
        public const uint Id = 775;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Result { get; set; }

        public GuildModificationResultMessage(byte result)
        {
            this.Result = result;
        }

        public GuildModificationResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Result);
        }

        public override void Deserialize(IDataReader reader)
        {
            Result = reader.ReadByte();
        }
    }
}

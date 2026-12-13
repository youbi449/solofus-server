namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceModificationResultMessage : Message
    {
        public const uint Id = 3693;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Result { get; set; }

        public AllianceModificationResultMessage(byte result)
        {
            this.Result = result;
        }

        public AllianceModificationResultMessage() { }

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

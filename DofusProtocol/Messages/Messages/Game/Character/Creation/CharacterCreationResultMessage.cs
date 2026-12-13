namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCreationResultMessage : Message
    {
        public const uint Id = 5979;
        public override uint MessageId
        {
            get { return Id; }
        }
        public sbyte Result { get; set; }
        public sbyte Reason { get; set; }

        public CharacterCreationResultMessage(sbyte result, sbyte reason = 0)
        {
            this.Result = result;
            this.Reason = reason;
        }

        public CharacterCreationResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteSByte(Result);
            writer.WriteSByte(Reason);
        }

        public override void Deserialize(IDataReader reader)
        {
            Result = reader.ReadSByte();
            Reason = reader.ReadSByte();
        }

    }
}

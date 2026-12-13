namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiValidationMessage : Message
    {
        public const uint Id = 7090;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Action { get; set; }
        public byte Code { get; set; }

        public HaapiValidationMessage(byte action, byte code)
        {
            this.Action = action;
            this.Code = code;
        }

        public HaapiValidationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Action);
            writer.WriteByte(Code);
        }

        public override void Deserialize(IDataReader reader)
        {
            Action = reader.ReadByte();
            Code = reader.ReadByte();
        }
    }
}

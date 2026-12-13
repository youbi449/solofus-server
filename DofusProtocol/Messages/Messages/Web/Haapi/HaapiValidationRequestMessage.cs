namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiValidationRequestMessage : Message
    {
        public const uint Id = 2930;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Transaction { get; set; }

        public HaapiValidationRequestMessage(string transaction)
        {
            this.Transaction = transaction;
        }

        public HaapiValidationRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Transaction ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Transaction = reader.ReadUTF();
        }
    }
}

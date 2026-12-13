namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiBuyValidationMessage : HaapiValidationMessage
    {
        public new const uint Id = 1448;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long Amount { get; set; }
        public string Email { get; set; }

        public HaapiBuyValidationMessage(long amount, string email)
        {
            this.Amount = amount;
            this.Email = email;
        }

        public HaapiBuyValidationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(Amount);
            writer.WriteUTF(Email ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Amount = reader.ReadVarLong();
            Email = reader.ReadUTF();
        }
    }
}

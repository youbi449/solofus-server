namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiConfirmationMessage : Message
    {
        public const uint Id = 5031;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long Kamas { get; set; }
        public long Amount { get; set; }
        public short Rate { get; set; }
        public byte Action { get; set; }
        public string Transaction { get; set; }

        public HaapiConfirmationMessage(long kamas, long amount, short rate, byte action, string transaction)
        {
            this.Kamas = kamas;
            this.Amount = amount;
            this.Rate = rate;
            this.Action = action;
            this.Transaction = transaction;
        }

        public HaapiConfirmationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(Kamas);
            writer.WriteVarLong(Amount);
            writer.WriteVarShort(Rate);
            writer.WriteByte(Action);
            writer.WriteUTF(Transaction ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Kamas = reader.ReadVarLong();
            Amount = reader.ReadVarLong();
            Rate = reader.ReadVarShort();
            Action = reader.ReadByte();
            Transaction = reader.ReadUTF();
        }
    }
}

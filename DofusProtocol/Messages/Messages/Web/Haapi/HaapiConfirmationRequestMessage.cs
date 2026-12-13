namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiConfirmationRequestMessage : Message
    {
        public const uint Id = 7674;
        public override uint MessageId
        {
            get { return Id; }
        }
        public long Kamas { get; set; }
        public long Ogrines { get; set; }
        public short Rate { get; set; }
        public byte Action { get; set; }

        public HaapiConfirmationRequestMessage(long kamas, long ogrines, short rate, byte action)
        {
            this.Kamas = kamas;
            this.Ogrines = ogrines;
            this.Rate = rate;
            this.Action = action;
        }

        public HaapiConfirmationRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarLong(Kamas);
            writer.WriteVarLong(Ogrines);
            writer.WriteVarShort(Rate);
            writer.WriteByte(Action);
        }

        public override void Deserialize(IDataReader reader)
        {
            Kamas = reader.ReadVarLong();
            Ogrines = reader.ReadVarLong();
            Rate = reader.ReadVarShort();
            Action = reader.ReadByte();
        }
    }
}

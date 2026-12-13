namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class DebtsDeleteMessage : Message
    {
        public const uint Id = 7828;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Reason { get; set; }
        public double[] Debts { get; set; }

        public DebtsDeleteMessage(byte reason, double[] debts)
        {
            this.Reason = reason;
            this.Debts = debts;
        }

        public DebtsDeleteMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Reason);
            writer.WriteShort((short)(Debts ?? new double[0]).Length);
            foreach (var item in Debts ?? new double[0])
            {
                writer.WriteDouble(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Reason = reader.ReadByte();
            {
                var count = reader.ReadUShort();
                Debts = new double[count];
                for (var i = 0; i < count; i++)
                {
                    Debts[i] = reader.ReadDouble();
                }
            }
        }
    }
}

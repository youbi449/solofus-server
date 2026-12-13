namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class DebtsUpdateMessage : Message
    {
        public const uint Id = 8856;
        public override uint MessageId
        {
            get { return Id; }
        }
        public byte Action { get; set; }
        public DebtInformation[] Debts { get; set; }

        public DebtsUpdateMessage(byte action, DebtInformation[] debts)
        {
            this.Action = action;
            this.Debts = debts;
        }

        public DebtsUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteByte(Action);
            writer.WriteShort((short)(Debts ?? new DebtInformation[0]).Length);
            foreach (var item in Debts ?? new DebtInformation[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            Action = reader.ReadByte();
            {
                var count = reader.ReadUShort();
                Debts = new DebtInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Debts[i] = ProtocolTypeManager.GetInstance<DebtInformation>(reader.ReadShort());
                    Debts[i].Deserialize(reader);
                }
            }
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorDialogQuestionExtendedMessage : TaxCollectorDialogQuestionBasicMessage
    {
        public new const uint Id = 8713;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort MaxPods { get; set; }
        public ushort Prospecting { get; set; }
        public BasicNamedAllianceInformations Alliance { get; set; }
        public byte TaxCollectorsCount { get; set; }
        public int TaxCollectorAttack { get; set; }
        public uint Pods { get; set; }
        public ulong ItemsValue { get; set; }

        public TaxCollectorDialogQuestionExtendedMessage(BasicAllianceInformations allianceInfo, ushort maxPods, ushort prospecting, BasicNamedAllianceInformations alliance, byte taxCollectorsCount, int taxCollectorAttack, uint pods, ulong itemsValue)
        {
            this.AllianceInfo = allianceInfo;
            this.MaxPods = maxPods;
            this.Prospecting = prospecting;
            this.Alliance = alliance;
            this.TaxCollectorsCount = taxCollectorsCount;
            this.TaxCollectorAttack = taxCollectorAttack;
            this.Pods = pods;
            this.ItemsValue = itemsValue;
        }

        public TaxCollectorDialogQuestionExtendedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarUShort(MaxPods);
            writer.WriteVarUShort(Prospecting);
            (Alliance ?? new BasicNamedAllianceInformations(0, string.Empty, string.Empty)).Serialize(writer);
            writer.WriteByte(TaxCollectorsCount);
            writer.WriteInt(TaxCollectorAttack);
            writer.WriteVarInt((int)Pods);
            writer.WriteVarULong(ItemsValue);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            MaxPods = reader.ReadVarUShort();
            Prospecting = reader.ReadVarUShort();
            Alliance = new BasicNamedAllianceInformations();
            Alliance.Deserialize(reader);
            TaxCollectorsCount = reader.ReadByte();
            TaxCollectorAttack = reader.ReadInt();
            Pods = (uint)reader.ReadVarInt();
            ItemsValue = reader.ReadVarULong();
        }

    }
}

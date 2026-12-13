namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeStartedTaxCollectorEquipmentMessage : Message
    {
        public const uint Id = 9293;
        public override uint MessageId
        {
            get { return Id; }
        }
        public TaxCollectorInformations Information { get; set; }

        public ExchangeStartedTaxCollectorEquipmentMessage(TaxCollectorInformations information)
        {
            this.Information = information;
        }

        public ExchangeStartedTaxCollectorEquipmentMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Information ?? new TaxCollectorInformations()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Information = new TaxCollectorInformations();
            Information.Deserialize(reader);
        }
    }
}

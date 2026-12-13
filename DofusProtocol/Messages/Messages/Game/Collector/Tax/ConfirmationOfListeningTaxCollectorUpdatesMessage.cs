namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ConfirmationOfListeningTaxCollectorUpdatesMessage : Message
    {
        public const uint Id = 1625;
        public override uint MessageId
        {
            get { return Id; }
        }
        public TaxCollectorInformations Information { get; set; }

        public ConfirmationOfListeningTaxCollectorUpdatesMessage(TaxCollectorInformations information)
        {
            this.Information = information;
        }

        public ConfirmationOfListeningTaxCollectorUpdatesMessage() { }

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

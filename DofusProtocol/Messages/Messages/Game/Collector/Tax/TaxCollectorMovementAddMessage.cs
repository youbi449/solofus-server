namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;
    using Stump.DofusProtocol.Types;

    [Serializable]
    public class TaxCollectorMovementAddMessage : Message
    {
        public const uint Id = 5917;

        public override uint MessageId
        {
            get { return Id; }
        }

        public TaxCollectorInformations Informations { get; set; }

        public TaxCollectorMovementAddMessage(TaxCollectorInformations informations)
        {
            Informations = informations;
        }

        public TaxCollectorMovementAddMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var informations = Informations ?? new TaxCollectorInformations();
            writer.WriteShort(informations.TypeId);
            informations.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Informations = ProtocolTypeManager.GetInstance<TaxCollectorInformations>(reader.ReadShort());
            Informations.Deserialize(reader);
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TrustStatusMessage : Message
    {
        // Dofus 2.73 protocol id (was 6267 in 2.51); single certified boolean in 2.73
        public const uint Id = 3339;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Certified { get; set; }

        public TrustStatusMessage(bool certified)
        {
            this.Certified = certified;
        }

        public TrustStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Certified);
        }

        public override void Deserialize(IDataReader reader)
        {
            Certified = reader.ReadBoolean();
        }

    }
}


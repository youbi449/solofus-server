namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CredentialsAcknowledgementMessage : Message
    {
        // Dofus 2.73 protocol id (was 6314 in 2.51)
        public const uint Id = 7628;
        public override uint MessageId
        {
            get { return Id; }
        }

        public CredentialsAcknowledgementMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}

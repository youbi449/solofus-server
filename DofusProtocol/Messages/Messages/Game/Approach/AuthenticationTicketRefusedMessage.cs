namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AuthenticationTicketRefusedMessage : Message
    {
        // Dofus 2.73 protocol id (was 112 in 2.51)
        public const uint Id = 5922;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AuthenticationTicketRefusedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}

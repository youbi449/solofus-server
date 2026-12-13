namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HelloGameMessage : Message
    {
        // Dofus 2.73 protocol id (was 101 in 2.51; 708 was GameFightReadyMessage in 2.51)
        public const uint Id = 708;
        public override uint MessageId
        {
            get { return Id; }
        }

        public HelloGameMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}

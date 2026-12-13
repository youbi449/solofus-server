namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PrismTeleportationRequestMessage : Message
    {
        public const uint Id = 7355;
        public override uint MessageId
        {
            get { return Id; }
        }

        public PrismTeleportationRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildLogbookInformationRequestMessage : Message
    {
        public const uint Id = 319;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildLogbookInformationRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

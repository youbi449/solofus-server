namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildIsThereAnyApplicationMessage : Message
    {
        public const uint Id = 5069;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildIsThereAnyApplicationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

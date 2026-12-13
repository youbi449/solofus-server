namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPlayerApplicationAbstractMessage : Message
    {
        public const uint Id = 4745;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildPlayerApplicationAbstractMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

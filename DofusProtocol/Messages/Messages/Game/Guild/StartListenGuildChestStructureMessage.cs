namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class StartListenGuildChestStructureMessage : Message
    {
        public const uint Id = 9892;
        public override uint MessageId
        {
            get { return Id; }
        }

        public StartListenGuildChestStructureMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

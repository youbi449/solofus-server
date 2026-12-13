namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForceAccountErrorMessage : Message
    {
        public const uint Id = 5352;
        public override uint MessageId
        {
            get { return Id; }
        }

        public ForceAccountErrorMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

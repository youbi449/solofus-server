namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterAlignmentWarEffortProgressionRequestMessage : Message
    {
        public const uint Id = 946;
        public override uint MessageId
        {
            get { return Id; }
        }

        public CharacterAlignmentWarEffortProgressionRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

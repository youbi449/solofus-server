namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class DebugClearHighlightCellsMessage : Message
    {
        public const uint Id = 3737;

        public override uint MessageId
        {
            get { return Id; }
        }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

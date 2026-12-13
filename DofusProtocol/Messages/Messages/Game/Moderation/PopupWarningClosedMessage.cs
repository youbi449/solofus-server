namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PopupWarningClosedMessage : Message
    {
        public const uint Id = 2757;
        public override uint MessageId
        {
            get { return Id; }
        }

        public PopupWarningClosedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

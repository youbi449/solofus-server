namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlliancePlayerNoApplicationInformationMessage : AlliancePlayerApplicationAbstractMessage
    {
        public new const uint Id = 7142;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AlliancePlayerNoApplicationInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

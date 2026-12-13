namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberStopWarningOnConnectionMessage : Message
    {
        public const uint Id = 1134;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceMemberStopWarningOnConnectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

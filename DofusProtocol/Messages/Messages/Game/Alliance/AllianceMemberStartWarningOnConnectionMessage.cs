namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberStartWarningOnConnectionMessage : Message
    {
        public const uint Id = 3707;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceMemberStartWarningOnConnectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

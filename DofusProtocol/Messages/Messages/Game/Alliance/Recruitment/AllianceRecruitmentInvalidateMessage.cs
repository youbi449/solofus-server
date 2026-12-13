namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRecruitmentInvalidateMessage : Message
    {
        public const uint Id = 523;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceRecruitmentInvalidateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

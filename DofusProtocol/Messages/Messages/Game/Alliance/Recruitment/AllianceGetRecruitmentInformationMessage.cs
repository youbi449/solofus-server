namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceGetRecruitmentInformationMessage : Message
    {
        public const uint Id = 1212;
        public override uint MessageId
        {
            get { return Id; }
        }

        public AllianceGetRecruitmentInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}

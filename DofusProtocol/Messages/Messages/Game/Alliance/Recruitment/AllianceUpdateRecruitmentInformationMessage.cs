namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceUpdateRecruitmentInformationMessage : Message
    {
        public const uint Id = 5387;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceRecruitmentInformation RecruitmentData { get; set; }

        public AllianceUpdateRecruitmentInformationMessage(AllianceRecruitmentInformation recruitmentData)
        {
            this.RecruitmentData = recruitmentData;
        }

        public AllianceUpdateRecruitmentInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (RecruitmentData ?? new AllianceRecruitmentInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            RecruitmentData = new AllianceRecruitmentInformation();
            RecruitmentData.Deserialize(reader);
        }
    }
}

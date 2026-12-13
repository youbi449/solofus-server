namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class UpdateRecruitmentInformationMessage : Message
    {
        public const uint Id = 691;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildRecruitmentInformation RecruitmentData { get; set; }

        public UpdateRecruitmentInformationMessage(GuildRecruitmentInformation recruitmentData)
        {
            this.RecruitmentData = recruitmentData;
        }

        public UpdateRecruitmentInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (RecruitmentData ?? new GuildRecruitmentInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            RecruitmentData = new GuildRecruitmentInformation();
            RecruitmentData.Deserialize(reader);
        }
    }
}

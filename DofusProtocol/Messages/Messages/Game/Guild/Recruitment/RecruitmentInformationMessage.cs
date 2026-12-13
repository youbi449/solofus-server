namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class RecruitmentInformationMessage : Message
    {
        public const uint Id = 8248;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GuildRecruitmentInformation RecruitmentData { get; set; }

        public RecruitmentInformationMessage(GuildRecruitmentInformation recruitmentData)
        {
            this.RecruitmentData = recruitmentData;
        }

        public RecruitmentInformationMessage() { }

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

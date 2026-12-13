namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceRecruitmentInformation : SocialRecruitmentInformation
    {
        public new const short Id = 4753;
        public override short TypeId
        {
            get { return Id; }
        }

        public AllianceRecruitmentInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
        }
    }
}

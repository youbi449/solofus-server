namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterMinimalSocialPublicInformations : CharacterMinimalInformations
    {
        public new const short Id = 5126;
        public override short TypeId
        {
            get { return Id; }
        }
        public RankPublicInformation Rank { get; set; }

        public CharacterMinimalSocialPublicInformations(RankPublicInformation rank)
        {
            this.Rank = rank;
        }

        public CharacterMinimalSocialPublicInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (Rank ?? new RankPublicInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Rank = new RankPublicInformation();
            Rank.Deserialize(reader);
        }
    }
}

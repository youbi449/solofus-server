namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialFightJoinRequestMessage : Message
    {
        public const uint Id = 335;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo SocialFightInfo { get; set; }

        public SocialFightJoinRequestMessage(SocialFightInfo socialFightInfo)
        {
            this.SocialFightInfo = socialFightInfo;
        }

        public SocialFightJoinRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (SocialFightInfo ?? new SocialFightInfo()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            SocialFightInfo = new SocialFightInfo();
            SocialFightInfo.Deserialize(reader);
        }
    }
}

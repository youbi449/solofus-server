namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialFightLeaveRequestMessage : Message
    {
        public const uint Id = 995;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo SocialFightInfo { get; set; }

        public SocialFightLeaveRequestMessage(SocialFightInfo socialFightInfo)
        {
            this.SocialFightInfo = socialFightInfo;
        }

        public SocialFightLeaveRequestMessage() { }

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

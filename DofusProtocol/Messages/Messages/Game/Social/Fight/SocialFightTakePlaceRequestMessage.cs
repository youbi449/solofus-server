namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialFightTakePlaceRequestMessage : Message
    {
        public const uint Id = 7755;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo SocialFightInfo { get; set; }
        public long ReplacedCharacterId { get; set; }

        public SocialFightTakePlaceRequestMessage(SocialFightInfo socialFightInfo, long replacedCharacterId)
        {
            this.SocialFightInfo = socialFightInfo;
            this.ReplacedCharacterId = replacedCharacterId;
        }

        public SocialFightTakePlaceRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (SocialFightInfo ?? new SocialFightInfo()).Serialize(writer);
            writer.WriteVarLong(ReplacedCharacterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            SocialFightInfo = new SocialFightInfo();
            SocialFightInfo.Deserialize(reader);
            ReplacedCharacterId = reader.ReadVarLong();
        }
    }
}

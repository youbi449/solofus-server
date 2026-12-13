namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightFinishedMessage : Message
    {
        public const uint Id = 1947;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo AllianceFightInfo { get; set; }

        public AllianceFightFinishedMessage(SocialFightInfo allianceFightInfo)
        {
            this.AllianceFightInfo = allianceFightInfo;
        }

        public AllianceFightFinishedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceFightInfo ?? new SocialFightInfo()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceFightInfo = new SocialFightInfo();
            AllianceFightInfo.Deserialize(reader);
        }
    }
}

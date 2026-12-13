namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightStartedMessage : Message
    {
        public const uint Id = 9676;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo AllianceFightInfo { get; set; }
        public FightPhase Phase { get; set; }

        public AllianceFightStartedMessage(SocialFightInfo allianceFightInfo, FightPhase phase)
        {
            this.AllianceFightInfo = allianceFightInfo;
            this.Phase = phase;
        }

        public AllianceFightStartedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceFightInfo ?? new SocialFightInfo()).Serialize(writer);
            (Phase ?? new FightPhase()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceFightInfo = new SocialFightInfo();
            AllianceFightInfo.Deserialize(reader);
            Phase = new FightPhase();
            Phase.Deserialize(reader);
        }
    }
}

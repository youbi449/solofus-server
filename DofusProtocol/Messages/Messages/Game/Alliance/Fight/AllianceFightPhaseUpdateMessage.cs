namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightPhaseUpdateMessage : Message
    {
        public const uint Id = 1193;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo AllianceFightInfo { get; set; }
        public FightPhase NewPhase { get; set; }

        public AllianceFightPhaseUpdateMessage(SocialFightInfo allianceFightInfo, FightPhase newPhase)
        {
            this.AllianceFightInfo = allianceFightInfo;
            this.NewPhase = newPhase;
        }

        public AllianceFightPhaseUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceFightInfo ?? new SocialFightInfo()).Serialize(writer);
            (NewPhase ?? new FightPhase()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceFightInfo = new SocialFightInfo();
            AllianceFightInfo.Deserialize(reader);
            NewPhase = new FightPhase();
            NewPhase.Deserialize(reader);
        }
    }
}

namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightFighterRemovedMessage : Message
    {
        public const uint Id = 944;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo AllianceFightInfo { get; set; }
        public long FighterId { get; set; }

        public AllianceFightFighterRemovedMessage(SocialFightInfo allianceFightInfo, long fighterId)
        {
            this.AllianceFightInfo = allianceFightInfo;
            this.FighterId = fighterId;
        }

        public AllianceFightFighterRemovedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceFightInfo ?? new SocialFightInfo()).Serialize(writer);
            writer.WriteVarLong(FighterId);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceFightInfo = new SocialFightInfo();
            AllianceFightInfo.Deserialize(reader);
            FighterId = reader.ReadVarLong();
        }
    }
}

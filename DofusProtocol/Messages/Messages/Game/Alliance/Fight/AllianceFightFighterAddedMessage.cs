namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightFighterAddedMessage : Message
    {
        public const uint Id = 5310;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFightInfo AllianceFightInfo { get; set; }
        public CharacterMinimalPlusLookInformations Fighter { get; set; }
        public byte Team { get; set; }

        public AllianceFightFighterAddedMessage(SocialFightInfo allianceFightInfo, CharacterMinimalPlusLookInformations fighter, byte team)
        {
            this.AllianceFightInfo = allianceFightInfo;
            this.Fighter = fighter;
            this.Team = team;
        }

        public AllianceFightFighterAddedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (AllianceFightInfo ?? new SocialFightInfo()).Serialize(writer);
            (Fighter ?? new CharacterMinimalPlusLookInformations()).Serialize(writer);
            writer.WriteByte(Team);
        }

        public override void Deserialize(IDataReader reader)
        {
            AllianceFightInfo = new SocialFightInfo();
            AllianceFightInfo.Deserialize(reader);
            Fighter = new CharacterMinimalPlusLookInformations();
            Fighter.Deserialize(reader);
            Team = reader.ReadByte();
        }
    }
}

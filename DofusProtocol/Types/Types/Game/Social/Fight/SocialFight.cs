namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SocialFight
    {
        public const short Id = 2810;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public SocialFightInfo SocialFightInfo { get; set; }
        public CharacterMinimalPlusLookInformations[] Attackers { get; set; }
        public CharacterMinimalPlusLookInformations[] Defenders { get; set; }
        public FightPhase Phase { get; set; }

        public SocialFight(SocialFightInfo socialFightInfo, CharacterMinimalPlusLookInformations[] attackers, CharacterMinimalPlusLookInformations[] defenders, FightPhase phase)
        {
            this.SocialFightInfo = socialFightInfo;
            this.Attackers = attackers;
            this.Defenders = defenders;
            this.Phase = phase;
        }

        public SocialFight() { }

        public virtual void Serialize(IDataWriter writer)
        {
            (SocialFightInfo ?? new SocialFightInfo()).Serialize(writer);
            writer.WriteShort((short)(Attackers ?? new CharacterMinimalPlusLookInformations[0]).Length);
            foreach (var item in Attackers ?? new CharacterMinimalPlusLookInformations[0])
            {
                item.Serialize(writer);
            }
            writer.WriteShort((short)(Defenders ?? new CharacterMinimalPlusLookInformations[0]).Length);
            foreach (var item in Defenders ?? new CharacterMinimalPlusLookInformations[0])
            {
                item.Serialize(writer);
            }
            (Phase ?? new FightPhase()).Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            SocialFightInfo = new SocialFightInfo();
            SocialFightInfo.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Attackers = new CharacterMinimalPlusLookInformations[count];
                for (var i = 0; i < count; i++)
                {
                    Attackers[i] = new CharacterMinimalPlusLookInformations();
                    Attackers[i].Deserialize(reader);
                }
            }
            {
                var count = reader.ReadUShort();
                Defenders = new CharacterMinimalPlusLookInformations[count];
                for (var i = 0; i < count; i++)
                {
                    Defenders[i] = new CharacterMinimalPlusLookInformations();
                    Defenders[i].Deserialize(reader);
                }
            }
            Phase = new FightPhase();
            Phase.Deserialize(reader);
        }
    }
}

using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier((int)MonsterIdEnum.MANIFESTATION_D_AIR)]
    public class ManifestationAir : Brain
    {
        public ManifestationAir(AIFighter fighter) : base(fighter)
        {
        }
    }

    [BrainIdentifier((int)MonsterIdEnum.MANIFESTATION_DE_FEU)]
    public class ManifestationFeu : Brain
    {
        public ManifestationFeu(AIFighter fighter) : base(fighter)
        {
        }
    }

    [BrainIdentifier((int)MonsterIdEnum.MANIFESTATION_D_EAU)]
    public class ManifestationEau : Brain
    {
        public ManifestationEau(AIFighter fighter) : base(fighter)
        {
        }
    }

    [BrainIdentifier((int)MonsterIdEnum.MANIFESTATION_DE_TERRE)]
    public class ManifestationTerre : Brain
    {
        public ManifestationTerre(AIFighter fighter) : base(fighter)
        {
        }
    }
}

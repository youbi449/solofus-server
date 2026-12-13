using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    internal static class SadidaSummonIdentity
    {
        // The live 2.73 spell effects resolve these templates as 5894/5896;
        // keep the legacy ids for older database fixtures.
        internal const int LiveTreeMonsterId = 5894;
        internal const int LiveFolleMonsterId = 5896;
        internal const int LegacyTreeMonsterId = (int)MonsterIdEnum.ARBRE;
        internal const int LegacyFolleMonsterId = (int)MonsterIdEnum.LA_FOLLE;

        internal static bool IsTreeMonsterId(int monsterId)
        {
            return monsterId == LiveTreeMonsterId || monsterId == LegacyTreeMonsterId;
        }

        internal static bool IsFolleMonsterId(int monsterId)
        {
            return monsterId == LiveFolleMonsterId || monsterId == LegacyFolleMonsterId;
        }

        internal static bool IsTree(SummonedMonster summon)
        {
            return summon != null
                && summon.Monster != null
                && IsTreeMonsterId(summon.Monster.MonsterId);
        }
    }
}

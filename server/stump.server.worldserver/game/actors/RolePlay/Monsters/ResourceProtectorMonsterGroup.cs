using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters
{
    public sealed class ResourceProtectorMonsterGroup : MonsterGroup
    {
        private readonly ResourceProtectorDefinition m_definition;
        private readonly int m_jobId;

        public ResourceProtectorMonsterGroup(int id, ObjectPosition position, ResourceProtectorDefinition definition, int jobId)
            : base(id, position)
        {
            m_definition = definition;
            m_jobId = jobId;
        }

        protected override FightPvM CreatePvMFight()
        {
            return FightManager.Instance.CreateResourceProtectorPvMFight(Map, m_definition, m_jobId);
        }
    }
}

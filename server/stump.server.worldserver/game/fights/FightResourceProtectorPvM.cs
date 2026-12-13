using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Maps;

namespace Stump.Server.WorldServer.Game.Fights
{
    public sealed class FightResourceProtectorPvM : FightPvM
    {
        private readonly ResourceProtectorDefinition m_definition;
        private readonly int m_jobId;

        public FightResourceProtectorPvM(int id, Map map, FightMonsterTeam defendersTeam, FightPlayerTeam challengersTeam,
            ResourceProtectorDefinition definition, int jobId)
            : base(id, map, defendersTeam, challengersTeam)
        {
            m_definition = definition;
            m_jobId = jobId;
            challengersTeam.AllowAutomaticCompanion = false;
            defendersTeam.AllowDungeonWaves = false;
            challengersTeam.ToggleOption(FightOptionsEnum.FIGHT_OPTION_SET_CLOSED);
        }

        protected override List<IFightResult> GetResults()
        {
            var results = base.GetResults();

            if (Winners != ChallengersTeam)
                return results;

            foreach (var result in results.OfType<FightPlayerResult>().Where(entry =>
                entry.CanLoot(ChallengersTeam) && !entry.Fighter.HasLeft()))
            {
                result.Loot.AddItem(new DroppedItem(m_definition.BagItemId, 1));
                result.Character.Jobs[m_jobId].Experience += ResourceProtectorCatalog.JobExperienceReward;
            }

            return results;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Spawns;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters
{
    public class MonsterGroupWithAlternatives : MonsterGroup
    {
        private int m_lastGroupMinPlayers;
        private Dictionary<int, List<Monster>> m_monstersByMembersCount = new Dictionary<int, List<Monster>>();

        public MonsterGroupWithAlternatives(int id, ObjectPosition position, SpawningPoolBase spawningPool = null)
            : base(id, position, spawningPool)
        {
        }

        public void AddMonster(Monster monster, int membersCount)
        {
            if (!m_monstersByMembersCount.ContainsKey(membersCount))
                m_monstersByMembersCount.Add(membersCount, new List<Monster>());

            m_monstersByMembersCount[membersCount].Add(monster);
            base.AddMonster(monster);
        }

        protected override int CountInitialFighters()
        {
            var key = DungeonAlternativeGroupRules.SelectKey(m_monstersByMembersCount.Keys, 1);
            return key > 0 ? m_monstersByMembersCount[key].Count : 0;
        }

        public override IEnumerable<MonsterFighter> CreateFighters(FightMonsterTeam team)
        {
            team.OpposedTeam.FighterAdded += OnFighterAddedOrRemoved;
            team.OpposedTeam.FighterRemoved += OnFighterAddedOrRemoved;
            team.Fight.FightStarted += FightOnFightStarted;
            m_lastGroupMinPlayers = 0;

            // Do not place the solo (key 1) pack here. Adventurers join during the
            // owner's AddFighter, before StartPlacement. Placing key 1 then replacing
            // it with key 5 leaves the old monsters on the client and ends the fight
            // when only the server-side pack is dead.
            return Enumerable.Empty<MonsterFighter>();
        }

        protected override void AfterChallengersJoined(FightPvM fight)
        {
            ApplyPartyComposition(fight.ChallengersTeam);
        }

        internal void ApplyPartyComposition(FightTeam challengers)
        {
            if (challengers?.Fight == null)
                return;

            var partySize = DungeonAlternativeGroupRules.CountPartyMembers(challengers.Fighters);
            var key = DungeonAlternativeGroupRules.SelectKey(m_monstersByMembersCount.Keys, partySize);
            if (key <= 0 || key == m_lastGroupMinPlayers)
                return;

            if (!m_monstersByMembersCount.TryGetValue(key, out var group) || group == null || group.Count == 0)
                return;

            var defenders = challengers.Fight.DefendersTeam;
            defenders.RemoveAllFighters();

            foreach (var monster in group)
                defenders.AddFighter(monster.CreateFighter(defenders));

            m_lastGroupMinPlayers = key;
        }

        private void FightOnFightStarted(IFight fight)
        {
            fight.ChallengersTeam.FighterAdded -= OnFighterAddedOrRemoved;
            fight.ChallengersTeam.FighterRemoved -= OnFighterAddedOrRemoved;
        }

        private void OnFighterAddedOrRemoved(FightTeam team, FightActor fighter)
        {
            if (team?.Fight == null || team.Fight.State == FightState.NotStarted)
                return;

            ApplyPartyComposition(team);
        }

        public override GroupMonsterStaticInformations GetGroupMonsterStaticInformations(Character character)
        {
            var displayedGroup = m_monstersByMembersCount.OrderByDescending(x => x.Key).FirstOrDefault().Value;

            return new GroupMonsterStaticInformationsWithAlternatives(displayedGroup.FirstOrDefault()?.GetMonsterInGroupLightInformations() ?? new MonsterInGroupLightInformations(),
                displayedGroup.Skip(1).Select(x => x.GetMonsterInGroupInformations()).ToArray(),
                m_monstersByMembersCount.OrderBy(x => x.Key).Select(x => new AlternativeMonstersInGroupLightInformations(x.Key, x.Value.Select(y => y.GetMonsterInGroupLightInformations()).ToArray())).ToArray());
        }
    }
}

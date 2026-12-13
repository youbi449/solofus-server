using MongoDB.Bson;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.PvP;
using Stump.Server.WorldServer.Handlers.Context;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Arena
{
    public class ArenaFight : Fight<ArenaTeam, ArenaTeam>
    {
        public ArenaFight(int id, Map fightMap, ArenaTeam defendersTeam, ArenaTeam challengersTeam, int mode)
            : base(id, fightMap, defendersTeam, challengersTeam)
        {
            ArenaMode = mode;
        }

        public override FightTypeEnum FightType => FightTypeEnum.FIGHT_TYPE_PVP_ARENA;

        public override bool IsPvP => false;

        public override bool IsMultiAccountRestricted => true;

        public override bool IsDeathTemporarily => true;

        public override bool CanKickPlayer => false;

        public int ArenaMode
        {
            get;
            private set;
        }

        public override void StartPlacement()
        {
            if (ArenaMode == 1)
                ContextHandler.SendGameRolePlayArenaRegistrationStatusMessage(Clients, false,
                           PvpArenaStepEnum.ARENA_STEP_STARTING_FIGHT, PvpArenaTypeEnum.ARENA_TYPE_1VS1);

            else
                ContextHandler.SendGameRolePlayArenaRegistrationStatusMessage(Clients, false,
                           PvpArenaStepEnum.ARENA_STEP_STARTING_FIGHT, PvpArenaTypeEnum.ARENA_TYPE_3VS3_TEAM);

            base.StartPlacement();

            m_placementTimer = Map.Area.CallDelayed(FightConfiguration.PlacementPhaseTime, StartFighting);
        }

        public override void StartFighting()
        {
            m_placementTimer.Dispose();

            base.StartFighting();
        }

        protected override void OnFightEnded()
        {
            if (ArenaMode == 1)
                ContextHandler.SendGameRolePlayArenaRegistrationStatusMessage(Clients, false,
                    PvpArenaStepEnum.ARENA_STEP_UNREGISTER, PvpArenaTypeEnum.ARENA_TYPE_1VS1);

            else
                ContextHandler.SendGameRolePlayArenaRegistrationStatusMessage(Clients, false,
                    PvpArenaStepEnum.ARENA_STEP_UNREGISTER, PvpArenaTypeEnum.ARENA_TYPE_3VS3_TEAM);

            base.OnFightEnded();
        }

        public override TimeSpan GetPlacementTimeLeft()
        {
            var timeleft = FightConfiguration.PlacementPhaseTime - (DateTime.Now - CreationTime).TotalMilliseconds;

            if (timeleft < 0)
                timeleft = 0;

            return TimeSpan.FromMilliseconds(timeleft);
        }

        protected override List<IFightResult> GetResults()
        {
            var challengersRank = GetTeamArenaRank(ChallengersTeam, ArenaMode);
            var defendersRank = GetTeamArenaRank(DefendersTeam, ArenaMode);

            if (challengersRank <= 0)
                challengersRank = defendersRank > 0 ? defendersRank : 1000;

            if (defendersRank <= 0)
                defendersRank = challengersRank > 0 ? challengersRank : 1000;

            var results = new List<IFightResult>();

            foreach (var fighter in GetFightersAndLeavers().OfType<CharacterFighter>())
            {
                if (fighter.Character == null)
                    continue;

                var outcome = fighter.GetFighterOutcome();
                var ownRank = ArenaMode == 1 ? fighter.Character.ArenaRank_1vs1 : fighter.Character.ArenaRank_3vs3;
                var opposedRank = fighter.Team == ChallengersTeam ? defendersRank : challengersRank;

                if (opposedRank <= 0)
                    opposedRank = ownRank > 0 ? ownRank : 1000;

                results.Add(new ArenaFightResult(fighter, outcome, fighter.Loot,
                    ArenaRankFormulas.AdjustRank(ownRank, opposedRank, outcome == FightOutcomeEnum.RESULT_VICTORY)));
            }

            AddAdventurerResults(results, adventurer => adventurer.GetFighterOutcome());

            return results;
        }

        static int GetTeamArenaRank(ArenaTeam team, int mode)
        {
            if (team == null)
                return 0;

            var ranks = team.GetAllFightersWithLeavers().OfType<CharacterFighter>()
                .Where(x => !(x.Character is BotCharacter))
                .Select(x => mode == 1 ? x.Character.ArenaRank_1vs1 : x.Character.ArenaRank_3vs3)
                .ToArray();

            return ranks.Length > 0 ? (int)ranks.Average() : 0;
        }

        protected override IEnumerable<IFightResult> GenerateLeaverResults(CharacterFighter leaver, out IFightResult leaverResult)
        {
            var rankLoose = CalculateRankLoose(leaver);

            leaverResult = null;

            var list = new List<IFightResult>();
            foreach (var fighter in GetFightersAndLeavers().OfType<CharacterFighter>())
            {
                var outcome = fighter.Team == leaver.Team
                    ? FightOutcomeEnum.RESULT_LOST
                    : FightOutcomeEnum.RESULT_VICTORY;

                var result = new ArenaFightResult(fighter, outcome, new FightLoot(), fighter == leaver ? rankLoose : 0, false);

                if (fighter == leaver)
                    leaverResult = result;

                list.Add(result);
            }

            AddAdventurerResults(list, adventurer => adventurer.Team == leaver.Team
                ? FightOutcomeEnum.RESULT_LOST
                : FightOutcomeEnum.RESULT_VICTORY);

            return list;
        }

        private void AddAdventurerResults(ICollection<IFightResult> results, Func<CompanionActor, FightOutcomeEnum> resolveOutcome)
        {
            foreach (var adventurer in GetFightersAndLeavers().OfType<CompanionActor>().Where(entry => entry.HasResult))
            {
                results.Add(adventurer.GetFightResult(resolveOutcome(adventurer)));
            }
        }

        protected override void OnPlayerLeft(FightActor fighter)
        {
            base.OnPlayerLeft(fighter);

            var characterFighter = fighter as CharacterFighter;
            if (characterFighter == null)
                return;

            if (characterFighter.IsDisconnected)
                return;

            characterFighter.Character.ToggleArenaPenality();

            if (characterFighter.Character.ArenaParty != null)
                characterFighter.Character.LeaveParty(characterFighter.Character.ArenaParty);

            var rankLoose = CalculateRankLoose(characterFighter);
            characterFighter.Character.UpdateArenaProperties(rankLoose, false, ArenaMode);
        }

        protected override void OnPlayerReadyToLeave(CharacterFighter characterFighter)
        {
            base.OnPlayerReadyToLeave(characterFighter);

            if (characterFighter.Character.ArenaParty != null)
                characterFighter.Character.LeaveParty(characterFighter.Character.ArenaParty);
        }

        protected override bool CanCancelFight() => false;

        protected static int CalculateRankLoose(CharacterFighter character)
        {
            var ownRank = character.Character.ArenaMode == 1 ? character.Character.ArenaRank_1vs1 : character.Character.ArenaRank_3vs3;
            var opposedTeamRank = GetTeamArenaRank(character.OpposedTeam as ArenaTeam, character.Character.ArenaMode);

            if (opposedTeamRank <= 0)
                opposedTeamRank = ownRank > 0 ? ownRank : 1000;

            return ArenaRankFormulas.AdjustRank(ownRank, opposedTeamRank, false);
        }

        protected override void OnDisposed()
        {
            var generatedAdventurers = Fighters.OfType<CompanionActor>()
                .Select(x => x.Master)
                .OfType<BotCharacter>()
                .Where(x => x.IsArenaGeneratedAdventurer)
                .Distinct()
                .ToArray();

            if (m_placementTimer != null)
                m_placementTimer.Dispose();

            base.OnDisposed();

            foreach (var adventurer in generatedAdventurers)
                adventurer.Dispose();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Alliances.Prisms;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Fights
{
    /// <summary>
    /// Combat joueurs contre prisme d'alliance (FIGHT_TYPE_PvPr) : le prisme est un monstre dans l'equipe defenseuse, que les membres
    /// de son alliance rejoignent pendant le placement (onglet Combats). Le combat s'arrete a la mort du prisme.
    /// </summary>
    public class FightPvPr : Fight<FightPrismDefenderTeam, FightPlayerTeam>
    {
        readonly Dictionary<FightActor, Map> m_defendersMaps = new Dictionary<FightActor, Map>();

        public FightPvPr(int id, Map fightMap, FightPrismDefenderTeam defendersTeam, FightPlayerTeam challengersTeam)
            : base(id, fightMap, defendersTeam, challengersTeam)
        {
        }

        public PrismNpc Prism { get; set; }

        /// <summary>Le prisme dans le combat (monstre 3451).</summary>
        public MonsterFighter PrismFighter { get; private set; }

        public override FightTypeEnum FightType => FightTypeEnum.FIGHT_TYPE_PvPr;

        public override bool IsPvP => true;

        public override bool IsMultiAccountRestricted => true;

        /// <summary>Fin du placement en millisecondes depuis 1970 (phase « rejoindre » de l'onglet Combats).</summary>
        public double PlacementEndTimestamp => new DateTimeOffset(CreationTime.AddMilliseconds(FightConfiguration.PlacementPhaseTime)).ToUnixTimeMilliseconds();

        public override void StartPlacement()
        {
            base.StartPlacement();

            m_placementTimer = Map.Area.CallDelayed(FightConfiguration.PlacementPhaseTime, StartFighting);
        }

        public override void StartFighting()
        {
            m_placementTimer?.Dispose();

            base.StartFighting();

            PrismManager.Instance.NotifyPhase(this, 0);

            // un prisme tue pendant le placement (MJ) ne laisse pas les defenseurs en vie prolonger le combat
            if (PrismFighter != null && PrismFighter.IsDead() && State == FightState.Fighting)
                EndFight();
        }

        protected override void OnFighterAdded(FightTeam team, FightActor actor)
        {
            if (actor is MonsterFighter monster && PrismFighter == null)
            {
                PrismFighter = monster;
                monster.Dead += OnPrismDead;
            }

            base.OnFighterAdded(team, actor);

            if (actor is CharacterFighter && Prism != null)
                PrismManager.Instance.NotifyFighterAdded(this, (CharacterFighter)actor, team == DefendersTeam);
        }

        protected override void OnFighterRemoved(FightTeam team, FightActor actor)
        {
            base.OnFighterRemoved(team, actor);

            if (actor is CharacterFighter && Prism != null)
                PrismManager.Instance.NotifyFighterRemoved(this, (CharacterFighter)actor);
        }

        /// <summary>Un defenseur est arrive d'une autre carte : on retient laquelle pour l'y ramener a la fin.</summary>
        public void RememberOrigin(FightActor defender, Map origin) => m_defendersMaps[defender] = origin;

        void OnPrismDead(FightActor fighter, FightActor killedBy)
        {
            if (State == FightState.Fighting)
                EndFight();
        }

        protected override void DeterminsWinners()
        {
            var prismDead = PrismFighter == null || PrismFighter.IsDead();
            var attackersDead = ChallengersTeam.AreAllDead();

            if (prismDead && !attackersDead)
            {
                Winners = ChallengersTeam;
                Losers = DefendersTeam;
                Draw = false;
            }
            else if (!prismDead && attackersDead)
            {
                Winners = DefendersTeam;
                Losers = ChallengersTeam;
                Draw = false;
            }
            else
                Draw = true;

            OnWinnersDetermined(Winners, Losers, Draw);
        }

        protected override List<IFightResult> GetResults()
        {
            return GetFightersAndLeavers()
                .Where(entry => !(entry is SummonedFighter))
                .Select(entry => entry.GetFightResult())
                .ToList();
        }

        protected override void OnWinnersDetermined(FightTeam winners, FightTeam losers, bool draw)
        {
            base.OnWinnersDetermined(winners, losers, draw);

            // les defenseurs venus d'ailleurs rentrent a la fin du combat
            foreach (var defender in DefendersTeam.Fighters.OfType<CharacterFighter>().Where(x => m_defendersMaps.ContainsKey(x)))
                defender.Character.NextMap = m_defendersMaps[defender];

            if (Prism != null)
                PrismManager.Instance.OnFightEnded(Prism, ChallengersTeam, !draw && winners == ChallengersTeam);
        }

        protected override void SendGameFightJoinMessage(CharacterFighter fighter)
        {
            ContextHandler.SendGameFightJoinMessage(fighter.Character.Client, true, true, IsStarted,
                IsStarted ? 0 : (int)GetPlacementTimeLeft().TotalMilliseconds / 100, FightType);
        }

        protected override bool CanCancelFight() => false;

        public override TimeSpan GetPlacementTimeLeft()
        {
            var left = FightConfiguration.PlacementPhaseTime - (DateTime.Now - CreationTime).TotalMilliseconds;
            return TimeSpan.FromMilliseconds(left < 0 ? 0 : left);
        }

        protected override void OnDisposed()
        {
            m_placementTimer?.Dispose();

            if (Prism != null)
                PrismManager.Instance.ReleaseFight(Prism, this);

            base.OnDisposed();
        }
    }
}

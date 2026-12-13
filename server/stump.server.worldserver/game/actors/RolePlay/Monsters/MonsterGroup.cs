using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Maps.Spawns;
using Stump.Server.WorldServer.Handlers.Context;
using Stump.Core.Extensions;
using Stump.Server.WorldServer.Game.Population;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters
{
    public class MonsterGroup : RolePlayActor, IContextDependant, IAutoMovedEntity
    {
        // Game rules: hardcoded on purpose, not configurable.
        // Official pacing: 1 star per week (7 * 24 * 3600 seconds per star).
        public static int StarsBonusRate = 604800;

        public static short StarsBonusLimit = 200;

        public const short ClientStarsBonusLimit = 300;

        public event Action<MonsterGroup, Character> EnterFight;
        public event Action<MonsterGroup, IFight> ExitFight;

        readonly List<Monster> m_monsters = new List<Monster>();

        public MonsterGroup(int id, ObjectPosition position, SpawningPoolBase spawningPool = null)
        {
            ContextualId = id;
            Position = position;
            CreationDate = DateTime.Now;
            SpawningPool = spawningPool;
        }

        public sealed override ObjectPosition Position
        {
            get { return base.Position; }
            protected set { base.Position = value; }
        }

        public IFight Fight
        {
            get;
            private set;
        }

        public override int Id
        {
            get { return ContextualId; }
            protected set { ContextualId = value; }
        }

        public int ContextualId
        {
            get;
            private set;
        }

        public SpawningPoolBase SpawningPool
        {
            get;
            set;
        }

        public GroupSize GroupSize
        {
            get;
            set;
        }

        public Monster Leader
        {
            get;
            private set;
        }

        public short AgeBonus
        {
            get
            {
                //Note: To find rate choose how many bonus per hour and then divise 60(1 hour) by bonus and multiply result by 60(seconds).
                //Note: Exemple for 20 bonus per hour. 60/20 = 3 * 60 = 180.
                var bonus = ( DateTime.Now - CreationDate ).TotalSeconds / (StarsBonusRate);

                if (bonus > StarsBonusLimit)
                    bonus = StarsBonusLimit;

                return (short) bonus;
            }
            set { CreationDate = DateTime.Now - TimeSpan.FromSeconds(value*StarsBonusRate); }
        }
        
        public DateTime NextMoveDate
        {
            get;
            set;
        }

        public DateTime LastMoveDate
        {
            get;
            private set;
        }

        public DateTime CreationDate
        {
            get;
            set;
        }

        public Character AuthorizedAgressor
        {
            get;
            set;
        }

        public override bool CanMove()
        {
            return true;
        }

        public override bool IsMoving()
        {
            return false;
        }

        public override bool StartMove(Path movementPath)
        {
            if (!CanMove() || movementPath.IsEmpty())
                return false;

            Position = movementPath.EndPathPosition;
            var keys = movementPath.GetServerPathKeys();

            Map.ForEach(entry => ContextHandler.SendGameMapMovementMessage(entry.Client, keys, this));

            // monsters movements are instants
            StopMove();
            LastMoveDate = DateTime.Now;

            return true;
        }

        public override bool StopMove() => false;

        public override bool StopMove(ObjectPosition currentObjectPosition) => false;

        public override bool MoveInstant(ObjectPosition destination) => false;

        public override bool Teleport(ObjectPosition destination, bool performCheck = true) => false;

        public void CheckAgression(Character character)
        {
            
            
                bool isPossible = false;
            

            foreach (var test in Position.Map.SubArea.GetMonstersAgression())
            {
                foreach (var tes in GetMonsters())
                {
                  
                    if (test.MonsterId == tes.Template.Id && character.IsOppositeAlignement(test.AlignmentId))
                        isPossible = true;
                }
            }
            if (Fight != null || !Position.Map.SubArea.IsAgressibleMonsters || !isPossible)
                return;

            var allCharacterMap = Map.GetAllCharacters().ToList();
            for (int i = 0; i < allCharacterMap.Count(); i++)
            {
                var distance = Position.Point.DistanceTo(allCharacterMap[i].Position.Point);
                if (distance <= 6)
                {
                    allCharacterMap[i].StopMove();
                    FightWith(allCharacterMap[i]);
                    return;
                }
            }
        }


        public void FightWith(Character character)
        {
            if (character.Map != Map)
                return;

            // only this character and his group can join the fight
            if (AuthorizedAgressor != null && AuthorizedAgressor != character && AuthorizedAgressor.Client.Connected)
            {
                ContextHandler.SendChallengeFightJoinRefusedMessage(character.Client, character, FighterRefusedReasonEnum.TEAM_LIMITED_BY_MAINCHARACTER);
                return;
            }

            var reason = character.CanAttack(this);

            if (reason != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
            {
                ContextHandler.SendChallengeFightJoinRefusedMessage(character.Client, character, reason);
                return;
            }

            if (Map.GetBlueFightPlacement().Length < CountInitialFighters())
            {
                ContextHandler.SendChallengeFightJoinRefusedMessage(character.Client, character, FighterRefusedReasonEnum.TEAM_LIMITED_BY_MAINCHARACTER);
                return;
            }

            Map.Leave(this);

            var fight = CreatePvMFight();

            // Alternative dungeon groups wait until adventurers have joined
            // before placing monsters (see AfterChallengersJoined). Regular
            // groups still place their CreateFighters() list first.
            foreach (var monster in CreateFighters(fight.DefendersTeam).ToArray())
                fight.DefendersTeam.AddFighter(monster);

            fight.ChallengersTeam.AddFighter(character.CreateFighter(fight.ChallengersTeam));
            AfterChallengersJoined(fight);

            Fight = fight;

            fight.StartPlacement();

            OnEnterFight(character);
            Fight.FightEnded += OnFightEnded;
        }

        protected virtual void AfterChallengersJoined(FightPvM fight)
        {
        }

        protected virtual FightPvM CreatePvMFight()
        {
            return FightManager.Instance.CreatePvMFight(Map);
        }

        public FightPopulationPvM FightWithPopulation(
            PopulationCharacter population,
            int maxDurationSeconds,
            int placementSeconds)
        {
            if (population == null || population.Map == null || population.Map != Map || Fight != null)
                return null;
            if (Map.GetRedFightPlacement().Length < 1 || Map.GetBlueFightPlacement().Length < CountInitialFighters())
                return null;

            BotCharacter combatant = null;
            FightPopulationPvM populationFight = null;
            ObjectPosition savedPosition = null;
            var groupLeftMap = false;

            try
            {
                // Build the full Adventurer before removing its lightweight roleplay actor.
                combatant = BotCharacter.CreatePopulationCombatant(population);
                savedPosition = PopulationManager.Instance.PrepareForFight(population);
                if (savedPosition == null)
                    throw new InvalidOperationException("Population actor could not enter combat.");

                var fight = FightManager.Instance.CreatePopulationPvMFight(
                    Map,
                    maxDurationSeconds,
                    placementSeconds);
                populationFight = fight;
                var spells = combatant.Spells.GetSpells()
                    .Select(entry => new Spell(entry.Template, (byte)entry.CurrentLevel))
                    .ToList();
                var adventurer = new CompanionActor(
                    combatant,
                    fight.ChallengersTeam,
                    combatant.Look.Clone(),
                    spells,
                    CompanionActor.DefaultSolofusCompanionGenericId,
                    fight.GetNextContextualId());

                fight.ChallengersTeam.AddFighter(adventurer);
                foreach (var monster in CreateFighters(fight.DefendersTeam).ToArray())
                    fight.DefendersTeam.AddFighter(monster);
                // Population fights use FightPopulationTeam and are not regular
                // FightPvM fights; alternative-group placement is handled only
                // by the regular player fight path above.

                combatant.Companion = adventurer;
                Map.Leave(this);
                groupLeftMap = true;
                Fight = fight;

                fight.FightEnded += endedFight =>
                {
                    combatant.Companion = null;
                    combatant.Dispose();
                    PopulationManager.Instance.RestoreAfterFight(population, savedPosition);
                    OnExitFight(endedFight);
                };

                fight.StartPlacement();
                return fight;
            }
            catch
            {
                Fight = null;
                populationFight?.AbortCreation();
                combatant?.Dispose();
                if (savedPosition != null)
                    PopulationManager.Instance.RestoreAfterFight(population, savedPosition);
                if (groupLeftMap && !Map.IsActor(this))
                    Map.Enter(this);
                throw;
            }
        }

        void OnFightEnded(IFight fight)
        {
            OnExitFight(fight);
        }

        protected virtual void OnEnterFight(Character character)
        {
            var handler = EnterFight;
            if (handler != null)
                handler(this, character);
        }

        protected virtual void OnExitFight(IFight fight)
        {
            Fight = null;

            var handler = ExitFight;
            if (handler != null) handler(this, fight);
        }

        public virtual IEnumerable<MonsterFighter> CreateFighters(FightMonsterTeam team) => m_monsters.Select(monster => monster.CreateFighter(team));

        public virtual void AddMonster(Monster monster)
        {
            monster.SetMonsterGroup(this);
            m_monsters.Add(monster);

            if (m_monsters.Count == 1)
                Leader = monster;

            Map.Refresh(this);
        }

        public virtual void RemoveMonster(Monster monster)
        {
            m_monsters.Remove(monster);

            if (m_monsters.Count == 0)
                Leader = null;

            Map.Refresh(this);
        }

        public virtual IEnumerable<Monster> GetMonsters()
        {
            return m_monsters;
        }

        public IEnumerable<Monster> GetMonstersWithoutLeader()
        {
            return GetMonsters().Where(entry => entry != Leader);
        }
       
        public virtual int Count() => m_monsters.Count;

        protected virtual int CountInitialFighters() => Count();

        // Un groupe sans chef, ou dont le chef n'a pas de grade/modèle (spawn de donjon dont les monstres n'ont pas pu être créés) : le montrer faisait
        // lever une NullReferenceException à l'envoi de la carte et le serveur déconnectait le joueur à son arrivée.
        public override bool CanBeSee(Maps.WorldObject byObj) => Leader?.Grade?.Template != null && Leader.Look != null && base.CanBeSee(byObj);

        public override GameContextActorInformations GetGameContextActorInformations(Character character)
                                                        => new GameRolePlayGroupMonsterInformations(Id,
                                                            Leader.Look.GetEntityLook(),
                                                            GetEntityDispositionInformations(),
                                                            false,
                                                            false,
                                                            false,
                                                            GetGroupMonsterStaticInformations(character),
                                                            0,
                                                            0);

        public virtual GroupMonsterStaticInformations GetGroupMonsterStaticInformations(Character character)
            => new GroupMonsterStaticInformations(Leader.GetMonsterInGroupLightInformations(),
                GetMonstersWithoutLeader().Select(entry => entry.GetMonsterInGroupInformations()).ToArray());

        public override string ToString() => string.Format("{0} monsters ({1})", m_monsters.Count, Id);
    }
}

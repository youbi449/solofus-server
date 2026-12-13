using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using NLog;
using Stump.Core.Attributes;
using Stump.Core.Extensions;
using Stump.Core.Pool;
using Stump.Core.Threading;
using Stump.Core.Timers;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.AI.Fights.Spells;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Database.Jobs;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Merchants;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.TaxCollectors;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Houses;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Stump.Server.WorldServer.Game.Maps.Cells.Triggers;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Maps.Spawns;
using Stump.Server.WorldServer.Game.Population;
using Stump.Server.WorldServer.Handlers.Basic;
using Stump.Server.WorldServer.Handlers.Context;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Stump.Server.WorldServer.Handlers.Interactives;
using MapRecord = Stump.Server.WorldServer.Database.World.Maps.MapRecord;
using Monster = Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters.Monster;
using MonsterGrade = Stump.Server.WorldServer.Database.Monsters.MonsterGrade;
using MonsterSpawn = Stump.Server.WorldServer.Database.Monsters.MonsterSpawn;
using NpcSpawn = Stump.Server.WorldServer.Database.Npcs.NpcSpawn;
using NpcTemplate = Stump.Server.WorldServer.Database.Npcs.NpcTemplate;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Dungeon;
using Stump.Server.WorldServer.Game.HavenBags;

namespace Stump.Server.WorldServer.Game.Maps
{
    public class Map : WorldObjectsContext, ICharacterContainer
    {
        //[Variable(true)]
        public static int MaxMerchantsPerMap = 5;

        [Variable(true)]
        public static int AutoMoveActorMaxInverval = 40;

        [Variable(true)]
        public static int AutoMoveActorMinInverval = 20;

        [Variable(true)]
        public static int AutoMoveActorMaxPerTick = 1;

        [Variable(true)]
        public static int InteractiveUseAdditionalDelay = 500;

        private const int MinimumFightPlacementCellsPerTeam = 8;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        #region Events

        public event Action<Map, RolePlayActor> ActorEnter;

        protected virtual void OnActorEnter(RolePlayActor actor)
        {
            OnEnter(actor);

            ActorEnter?.Invoke(this, actor);
        }

        public event Action<Map, RolePlayActor> ActorLeave;

        protected virtual void OnActorLeave(RolePlayActor actor)
        {
            OnLeave(actor);

            ActorLeave?.Invoke(this, actor);
        }

        public event Action<Map, WorldObjectItem> ObjectItemEnter;

        protected virtual void OnObjectItemEnter(WorldObjectItem objectItem)
        {
            OnObjectEnter(objectItem);

            ObjectItemEnter?.Invoke(this, objectItem);
        }

        public event Action<Map, WorldObjectItem> ObjectItemLeave;

        protected virtual void OnObjectItemLeave(WorldObjectItem objectItem)
        {
            OnObjectLeave(objectItem);

            ObjectItemLeave?.Invoke(this, objectItem);
        }

        public event Action<Map, IFight> FightCreated;

        protected virtual void OnFightCreated(IFight fight)
        {
            FightCreated?.Invoke(this, fight);
        }

        public event Action<Map, IFight> FightRemoved;

        protected virtual void OnFightRemoved(IFight fight)
        {
            FightRemoved?.Invoke(this, fight);
        }

        public event Action<Map, InteractiveObject> InteractiveSpawned;

        public event Action<Map, InteractiveObject> InteractiveUnSpawned;

        public event Action<Map, Character, InteractiveObject, Skill> InteractiveUsed;

        protected virtual void OnInteractiveUsed(Character user, InteractiveObject interactive, Skill skill, int? clientElementId = null)
        {
            InteractiveHandler.SendInteractiveUsedMessage(Clients, user, interactive, skill, clientElementId);

            InteractiveUsed?.Invoke(this, user, interactive, skill);
        }

        public event Action<Map, Character, InteractiveObject, Skill> InteractiveUseEnded;

        protected virtual void OnInteractiveUseEnded(Character user, InteractiveObject interactive, Skill skill, int? clientElementId = null)
        {
            InteractiveHandler.SendInteractiveUseEndedMessage(Clients, interactive, skill, clientElementId);

            InteractiveUseEnded?.Invoke(this, user, interactive, skill);
        }

        #endregion

        #region Constructors

        static Map()
        {
            PointsGrid = new MapPoint[MapPoint.MapSize];

            for (short i = 0; i < MapPoint.MapSize; i++)
            {
                // i is a cell
                PointsGrid[i] = new MapPoint(i);
            }
        }

        public Map(MapRecord record)
        {
            Record = record;

            InitializeValidators();
            UpdateMapArrounds();
            UpdateCells();
            UpdateFightPlacements();
        }

        public void UpdateMapArrounds()
        {
            m_clientMapsAround.Clear();

            if (Record.ClientTopNeighbourId != -1 && !m_clientMapsAround.ContainsKey(Record.ClientTopNeighbourId))
                m_clientMapsAround.Add(Record.ClientTopNeighbourId, MapNeighbour.Top);

            if (Record.ClientBottomNeighbourId != -1 && !m_clientMapsAround.ContainsKey(Record.ClientBottomNeighbourId))
                m_clientMapsAround.Add(Record.ClientBottomNeighbourId, MapNeighbour.Bottom);

            if (Record.ClientLeftNeighbourId != -1 && !m_clientMapsAround.ContainsKey(Record.ClientLeftNeighbourId))
                m_clientMapsAround.Add(Record.ClientLeftNeighbourId, MapNeighbour.Left);

            if (Record.ClientRightNeighbourId != -1 && !m_clientMapsAround.ContainsKey(Record.ClientRightNeighbourId))
                m_clientMapsAround.Add(Record.ClientRightNeighbourId, MapNeighbour.Right);
        }

        public void UpdateFightPlacements(byte nbFighters = 0)
        {
            var recordBlueCells = Record.BlueFightCells;
            var recordRedCells = Record.RedFightCells;

            // Authored placements win as soon as both sides exist.
            // Requiring 8+ cells discarded Kolizeum CSV (6/6 or 1/1) and fell back
            // to a contiguous zone split that put teams in melee.
            if (recordBlueCells.Length > 0 && recordRedCells.Length > 0)
            {
                m_bluePlacement = recordBlueCells.Select(entry => Cells[entry]).ToArray();
                m_redPlacement = recordRedCells.Select(entry => Cells[entry]).ToArray();
                return;
            }

            var clientBlueCells = Cells.Where(x => x.Blue).ToArray();
            var clientRedCells = Cells.Where(x => x.Red).ToArray();

            if (clientBlueCells.Length > 0 && clientRedCells.Length > 0)
            {
                m_bluePlacement = clientBlueCells;
                m_redPlacement = clientRedCells;
                return;
            }

            var interactiveCells = GetInteractiveObjects().Select(y => y.Cell).ToArray();
            var candidateCells = Cells
                .Where(x => x.Walkable &&
                            !x.FarmCell &&
                            !x.NonWalkableDuringFight &&
                            !x.NonWalkableDuringRP &&
                            !interactiveCells.Contains(x))
                .ToArray();

            if (candidateCells.Length < MinimumFightPlacementCellsPerTeam * 2)
            {
                m_bluePlacement = new Cell[0];
                m_redPlacement = new Cell[0];
                return;
            }

            var rand = new AsyncRandom();
            var enums = (SpellShapeEnum[])Enum.GetValues(typeof(SpellShapeEnum));
            var shape = enums.Where(x => x != SpellShapeEnum.I && x != SpellShapeEnum.A && x != SpellShapeEnum.a).Shuffle().FirstOrDefault();
            var zone = new Zone(shape, (byte)rand.Next(16, 20), (byte)rand.Next(1, 3));
            var center = GetRandomWalkableCell(x => !x.FarmCell && !x.NonWalkableDuringFight);
            var fightCells = center == null
                ? new Cell[0]
                : zone.GetCells(center, this)
                    .Where(x => candidateCells.Contains(x))
                    .ToArray();

            var generatedCells = fightCells.Length >= MinimumFightPlacementCellsPerTeam * 2
                ? fightCells
                : candidateCells.Shuffle().Take(MinimumFightPlacementCellsPerTeam * 2).ToArray();

            m_bluePlacement = generatedCells.Take(MinimumFightPlacementCellsPerTeam).ToArray();
            m_redPlacement = generatedCells.Skip(MinimumFightPlacementCellsPerTeam).Take(MinimumFightPlacementCellsPerTeam).ToArray();
        }

        public void UpdateCells()
        {
            CellsInfoProvider = new MapCellsInformationProvider(this);

            var middle = new MapPoint((int)MapPoint.MapWidth / 2, (int)MapPoint.MapHeight / 2);
            m_freeCells = Cells.Where(entry => CellsInfoProvider.IsCellWalkable(entry.Id)).
                OrderBy(x => middle.ManhattanDistanceTo(x)).ToArray();
        }

        public void UpdateAvailableJobs()
        {
            AvailableJobs = m_interactives.Values.SelectMany(x => x.GetSkills()).OfType<SkillCraft>().
                Select(x => JobManager.Instance.GetJobTemplate(x.SkillTemplate.ParentJobId)).ToArray();
        }

        #endregion

        #region Properties

        /// <summary>
        /// Array that associate a cell to a map point
        /// </summary>
        public static MapPoint[] PointsGrid;

        private readonly List<WorldObjectItem> m_objectItems = new List<WorldObjectItem>();
        private readonly List<RolePlayActor> m_actors = new List<RolePlayActor>();
        private readonly ConcurrentDictionary<int, RolePlayActor> m_actorsMap = new ConcurrentDictionary<int, RolePlayActor>();
        private readonly UniqueIdProvider m_contextualIds = new UniqueIdProvider(0);
        private readonly List<IFight> m_fights = new List<IFight>();
        private readonly Dictionary<int, InteractiveObject> m_interactives = new Dictionary<int, InteractiveObject>();
        private readonly Dictionary<int, MapNeighbour> m_clientMapsAround = new Dictionary<int, MapNeighbour>();
        private readonly Dictionary<Cell, List<CellTrigger>> m_cellsTriggers = new Dictionary<Cell, List<CellTrigger>>();
        private readonly List<MonsterSpawn> m_monsterSpawns = new List<MonsterSpawn>();
        private TimedTimerEntry m_autoMoveTimer;

        private Map m_bottomNeighbour;
        private Map m_leftNeighbour;
        private Map m_rightNeighbour;
        private Map m_topNeighbour;
        private Cell[] m_redPlacement;
        private Cell[] m_bluePlacement;
        private Cell[] m_freeCells;

        public MapRecord Record
        {
            get;
            private set;
        }

        public int Id
        {
            get { return Record.Id; }
        }

        public override Cell[] Cells
        {
            get { return Record.Cells; }
        }

        protected override IReadOnlyCollection<WorldObject> Objects
        {
            get
            {
                return Actors;
            }
        }

        public IReadOnlyCollection<RolePlayActor> Actors
        {
            get { return m_actors.AsReadOnly(); }
        }
        public MapCellsInformationProvider CellsInfoProvider
        {
            get;
            private set;
        }

        public SubArea SubArea
        {
            get;
            internal set;
        }

#if DEBUG
        private Area m_areaOverride;
#endif

        public Area Area
        {
            get
            {
#if DEBUG
                return m_areaOverride ?? SubArea.Area;
#else
                return SubArea.Area;
#endif
            }
        }

#if DEBUG
        internal void SetAreaForTest(Area testArea)
        {
            m_areaOverride = testArea;
        }
#endif

        public SuperArea SuperArea
        {
            get { return Area.SuperArea; }
        }

        private readonly List<SpawningPoolBase> m_spawningPools = new List<SpawningPoolBase>();

        public ReadOnlyCollection<SpawningPoolBase> SpawningPools
        {
            get { return m_spawningPools.AsReadOnly(); }
        }
        public uint RelativeId
        {
            get { return Record.RelativeId; }
        }

        public int MapType
        {
            get { return Record.MapType; }
        }

        public Point Position
        {
            get { return Record.Position.Pos; }
        }

        public bool Outdoor
        {
            get { return Record.Outdoor; }
        }

        public int Capabilities
        {
            get
            {
                return Record.Position != null ? Record.Position.Capabilities : 0xFFFF;
            }
        }

        public int TopNeighbourId
        {
            get { return Record.TopNeighbourId; }
            set { Record.TopNeighbourId = value; }
        }

        public Map TopNeighbour
        {
            get
            {
                return TopNeighbourId != -1 ? m_topNeighbour ?? (m_topNeighbour = World.Instance.GetMap(TopNeighbourId)) : null;
            }
            set
            {
                m_topNeighbour = value;
                TopNeighbourId = value != null ? value.Id : -1;
            }
        }

        public int BottomNeighbourId
        {
            get { return Record.BottomNeighbourId; }
            set { Record.BottomNeighbourId = value; }
        }

        public Map BottomNeighbour
        {
            get
            {
                return BottomNeighbourId != -1 ? m_bottomNeighbour ?? (m_bottomNeighbour = World.Instance.GetMap(BottomNeighbourId)) : null;
            }
            set
            {
                m_bottomNeighbour = value;
                BottomNeighbourId = value != null ? value.Id : -1;
            }
        }

        public int LeftNeighbourId
        {
            get { return Record.LeftNeighbourId; }
            set { Record.LeftNeighbourId = value; }
        }

        public Map LeftNeighbour
        {
            get
            {
                return LeftNeighbourId != -1
                    ? m_leftNeighbour ?? (m_leftNeighbour = World.Instance.GetMap(LeftNeighbourId))
                    : null;
            }
            set
            {
                m_leftNeighbour = value;
                LeftNeighbourId = value != null ? value.Id : -1;
            }
        }

        public int RightNeighbourId
        {
            get { return Record.RightNeighbourId; }
            set { Record.RightNeighbourId = value; }
        }

        public Map RightNeighbour
        {
            get
            {
                return RightNeighbourId != -1 ? m_rightNeighbour ?? (m_rightNeighbour = World.Instance.GetMap(RightNeighbourId)) : null;
            }
            set
            {
                m_rightNeighbour = value;
                RightNeighbourId = value != null ? value.Id : -1;
            }
        }

        public uint ShadowBonusOnEntities
        {
            get { return Record.ShadowBonusOnEntities; }
            set { Record.ShadowBonusOnEntities = value; }
        }

        public bool UseLowpassFilter
        {
            get { return Record.UseLowpassFilter; }
            set { Record.UseLowpassFilter = value; }
        }

        public bool UseReverb
        {
            get { return Record.UseReverb; }
            set { Record.UseReverb = value; }
        }

        public int PresetId
        {
            get { return Record.PresetId; }
        }

        public int WorldMap => Record.Position.WorldMap;
        public bool HasPriorityOnWorldmap => Record.Position.HasPriorityOnWorldmap;

        public InteractiveObject Zaap
        {
            get
            {
                var interactives = GetInteractiveObjects();
                if (interactives != null && interactives.Count() > 0)
                {
                    return interactives.FirstOrDefault(x => x.Template != null && x.Template.Type == InteractiveTypeEnum.TYPE_ZAAP);
                }
                return null;
            }
        }

        public bool ContainsZaap => Zaap != null;

        public InteractiveObject Zaapi
        {
            get
            {
                var interactives = GetInteractiveObjects();
                if (interactives != null && interactives.Count() > 0)
                {
                    return interactives.FirstOrDefault(x => x.Template != null && x.Template.Type == InteractiveTypeEnum.TYPE_ZAAPI);
                }
                return null;
            }
        }

        public bool IsMuted
        {
            get;
            private set;
        }

        protected TimedTimerEntry DroppedItemsCleaner
        {
            get;
            set;
        }

        public JobTemplate[] AvailableJobs
        {
            get;
            private set;
        }

        public bool IsInstantiated
        {
            get { return Record.IsInstantiated; }
        }

        #endregion

        #region Restrictions

        public bool AllowChallenge
        {
            get { return (Capabilities & 1) != 0; }
        }

        public bool AllowAggression
        {
            get { return (Capabilities & 2) != 0; }
        }

        public bool AllowTeleportTo
        {
            get { return (Capabilities & 4) != 0; }
        }

        public bool AllowTeleportFrom
        {
            get { return (Capabilities & 8) != 0; }
        }

        public bool AllowExchangesBetweenPlayers
        {
            get { return (Capabilities & 16) != 0; }
        }

        public bool AllowHumanVendor
        {
            get { return (Capabilities & 32) != 0; }
        }

        public bool AllowCollector
        {
            get { return (Capabilities & 64) != 0; }
        }

        public bool AllowSoulCapture
        {
            get { return (Capabilities & 128) != 0; }
        }

        public bool AllowSoulSummon
        {
            get { return (Capabilities & 256) != 0; }
        }

        public bool AllowTavernRegen
        {
            get { return (Capabilities & 512) != 0; }
        }

        public bool AllowTombMode
        {
            get { return (Capabilities & 1024) != 0; }
        }

        public bool AllowTeleportEverywhere
        {
            get { return (Capabilities & 2048) != 0; }
        }

        public bool AllowFightChallenges
        {
            get { return (Capabilities & 4096) != 0; }
        }

        #endregion

        #region Npcs

        public Npc SpawnNpc(NpcTemplate template, ObjectPosition position, ActorLook look)
        {
            if (position.Map != this)
                throw new Exception("Try to spawn a npc on the wrong map");

            var id = GetNextContextualId();

            var npc = new Npc(id, template, position, look);
            template.OnNpcSpawned(npc);

            Enter(npc);

            return npc;
        }

        public Npc SpawnNpc(NpcSpawn spawn)
        {
            var position = spawn.GetPosition();

            if (position.Map != this)
                throw new Exception("Try to spawn a npc on the wrong map");

            var id = GetNextContextualId();

            var npc = new Npc(id, spawn);
            spawn.Template.OnNpcSpawned(npc);

            Enter(npc);

            return npc;
        }

        public bool UnSpawnNpc(short id)
        {
            var npc = GetActor<Npc>(id);

            if (npc == null)
                return false;

            Leave(npc);

            return true;
        }

        public void UnSpawnNpc(Npc npc)
        {
            if (GetActor<Npc>(npc.Id) != npc)
                throw new Exception(string.Format("Npc with id {0} not found, cannot unspawn an unexistant npc", npc.Id));

            Leave(npc);
        }

        #endregion

        #region TaxCollector

        public TaxCollectorNpc TaxCollector
        {
            get;
            private set;
        }

        #endregion

        #region Interactives
        public InteractiveObject SpawnInteractive(InteractiveSpawn spawn)
        {
            var interactiveObject = new InteractiveObject(this, spawn);

            //if (interactiveObject.Template != null && interactiveObject.Template.Type == InteractiveTypeEnum.TYPE_ZAAP)
            //{
            //    if (Zaap != null)
            //        logger.Error("Cannot add a second zaap on the map");

            //    Zaap = interactiveObject;
            //}
            //else if (interactiveObject.Template != null && interactiveObject.Template.Type == InteractiveTypeEnum.TYPE_ZAAPI)
            //{
            //    if (Zaapi != null)
            //        logger.Error("Cannot add a second zaapi on the map");

            //    Zaapi = interactiveObject;
            //}

            if (m_interactives.ContainsKey(interactiveObject.Id))
            {
                logger.Error("Interactive object {0} already exists on map {1}", interactiveObject.Id, Id);
                return null;
            }

            m_interactives.Add(interactiveObject.Id, interactiveObject);
            Area.Enter(interactiveObject);

            OnInteractiveSpawned(interactiveObject);

            //logger.Debug("Spawn interactive {0}", interactiveObject.Id);

            return interactiveObject;
        }

        protected virtual void OnInteractiveSpawned(InteractiveObject interactive)
        {
            InteractiveSpawned?.Invoke(this, interactive);
        }

        public void UnSpawnInteractive(InteractiveObject interactive)
        {
            //if (interactive.Template != null && interactive.Template.Type == InteractiveTypeEnum.TYPE_ZAAP && Zaap != null)
            //    Zaap = null;
            //else if (interactive.Template != null && interactive.Template.Type == InteractiveTypeEnum.TYPE_ZAAPI && Zaapi != null)
            //    Zaapi = null;

            interactive.Delete();
            m_interactives.Remove(interactive.Id);
            Area.Leave(interactive);

            OnInteractiveUnSpawned(interactive);
        }

        protected virtual void OnInteractiveUnSpawned(InteractiveObject interactive)
        {
            InteractiveUnSpawned?.Invoke(this, interactive);
        }

        public bool UseInteractiveObject(Character character, int elementId, int skillId)
        {
            var interactiveObject = GetInteractiveObjectByElementId(elementId, skillId);

            if (interactiveObject == null)
            {
                InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skillId);
                return false;
            }

            var adjacentCells = interactiveObject.Position.Point.GetAdjacentCells(true).
                Where(x => x.IsInMap()).Select(x => Cells[x.CellId]).ToArray();
            //TODO Correct the distance
            // user must be near the interactive if possible
            //if (adjacentCells.Any(x => x.Walkable) && 
            //    character.Position.Point.ManhattanDistanceTo(interactiveObject.Position.Point) < 3)
            //{
            //    InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, interactiveId, skillId);
            //    return false;
            //}

            var skill = interactiveObject.GetSkill(skillId);
            if (skill is SkillHarvest && interactiveObject.State != InteractiveStateEnum.STATE_NORMAL)
            {
                InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skillId);
                return false;
            }
            if (skill == null)
            {
                InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skillId);
                return false;
            }

            if (!skill.AreConditionsFilled(character))
            {
                // Conditions non satisfaites
                character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 1);
                return false;
            }

            if (!skill.CanUse(character) || character.CurrentUsedSkill != null)
            {
                InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skillId);
                return false;
            }

            // A sun or door is handled by the movement confirmation path below.
            // Some clients still send the activation packet directly. Convert
            // that packet into a walk, but never execute SkillTeleport here.
            if (skill is SkillTeleport teleport &&
                teleport.SkillTemplate.Id == (int)SkillTemplateEnum.POINT_OUT_AN_EXIT &&
                string.IsNullOrEmpty(teleport.ItemsParameter))
            {
                // The 2.73 client sets RoleplayMovementFrame._canMove = false as soon as it
                // sends this activation packet, and only InteractiveUsedMessage /
                // InteractiveUseEndedMessage / InteractiveUseErrorMessage clears it.
                // Elements carrying several skills (e.g. a door with two Teleport entries)
                // always take that client path, so leaving it unanswered locks every later
                // click until the player relogs. Answer it whatever happens.
                OnInteractiveUsed(character, interactiveObject, skill, elementId);

                var started = TryStartDecorativeExitMovement(character, teleport);
                if (started)
                    OnInteractiveUseEnded(character, interactiveObject, skill, elementId);
                else
                    InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skill.SkillTemplate.Id);

                return started;
            }

            OnInteractiveUsed(character, interactiveObject, skill, elementId);

            var delay = skill.StartExecute(character);

            if (delay > 0)
            {
                character.SetCurrentSkill(skill);
                Area.CallDelayed(delay + InteractiveUseAdditionalDelay, () => InteractiveUsedCallback(character, skill, elementId));
            }
            else if (delay == 0)
                InteractiveUsedCallback(character, skill, elementId);
            else if (delay < 0)
            {
                InteractiveHandler.SendInteractiveUseErrorMessage(character.Client, elementId, skillId);
                return false;
            }

            return true;
        }

        private bool TryStartDecorativeExitMovement(Character character, SkillTeleport teleport)
        {
            if (character.IsFighting() || character.Cell == null || teleport.InteractiveObject == null)
                return false;

            var exitCell = teleport.InteractiveObject.Position.Cell;
            if (exitCell == null || !IsCellWalkable(exitCell))
                return false;

            var pathfinder = new Pathfinder(CellsInfoProvider);
            var path = pathfinder.FindPath(character.Cell.Id, exitCell.Id, true);
            if (path == null || path.IsEmpty() || path.StartCell.Id != character.Cell.Id || path.EndCell.Id != exitCell.Id)
                return false;

            return character.StartMove(path);
        }

        private void InteractiveUsedCallback(Character character, Skill skill, int clientElementId)
        {
            // A delayed interactive action belongs to this map and to the
            // skill that started it. Teleports/map changes reset the character's
            // current skill, but the old area's timer still fires. Do not finish
            // the old action on the new map: doing so can send reward packets
            // before the client has rebuilt its player entity and crash 2.73.
            if (character == null || skill == null || character.Map != this || character.CurrentUsedSkill != skill)
            {
                skill?.CancelExecute(character);
                return;
            }

            // EndExecute can throw (e.g. MySQL DataReader conflict while rebinding
            // shortcuts after harvest). Always clear the skill and notify the client
            // or the player stays locked with no GameMapMovementRequestMessage.
            try
            {
                skill.EndExecute(character);
            }
            catch (Exception ex)
            {
                logger.Error("Interactive EndExecute failed for {0} skill={1}: {2}",
                    character?.Name, skill?.SkillTemplate?.Id, ex);
            }
            finally
            {
                character.ResetCurrentSkill();
                OnInteractiveUseEnded(character, skill.InteractiveObject, skill, clientElementId);
            }
        }

        public void Refresh(InteractiveObject interactive)
        {
            foreach (var character in GetAllCharacters().Where(character => !(character is BotCharacter)))
            {
                InteractiveHandler.SendInteractiveElementUpdatedMessage(character.Client, character, interactive);
            }
        }

        #endregion

        #region Monsters

        public int MonsterSpawnsCount => m_monsterSpawns.Count;

        public ReadOnlyCollection<MonsterSpawn> MonsterSpawns => m_monsterSpawns.AsReadOnly();

        public bool CanSpawnMonsters() =>
            !ContainsZaap &&
            m_bluePlacement != null &&
            m_redPlacement != null &&
            m_bluePlacement.Length >= MinimumFightPlacementCellsPerTeam &&
            m_redPlacement.Length >= MinimumFightPlacementCellsPerTeam;

        public void AddSpawningPool(SpawningPoolBase spawningPool)
        {
            m_spawningPools.Add(spawningPool);
        }

        public bool RemoveSpawningPool(SpawningPoolBase spawningPool)
        {
            spawningPool.StopAutoSpawn();

            return m_spawningPools.Remove(spawningPool);
        }

        public void ClearSpawningPools()
        {
            foreach (var pool in SpawningPools.ToArray())
            {
                RemoveSpawningPool(pool);
            }
        }

        public void EnableClassicalMonsterSpawns()
        {
            if (!CanSpawnMonsters())
                return;

            var pools = SpawningPools.OfType<ClassicalSpawningPool>().ToArray();

            if (pools.Length == 0)
            {
                var pool = new ClassicalSpawningPool(this, SubArea.GetMonsterSpawnInterval());

                AddSpawningPool(pool);
                pool.StartAutoSpawn();
            }

            foreach (var pool in pools)
            {
                pool.StartAutoSpawn();
            }
        }

        public void DisableClassicalMonsterSpawns()
        {
            foreach (var actor in GetActors<MonsterGroup>().Where(actor => actor.GetMonsters().All(entry => MonsterSpawns.Any(spawn => spawn.MonsterId == entry.Template.Id))).ToArray())
            {
                Leave(actor);
            }

            foreach (var spawningPool in SpawningPools.OfType<ClassicalSpawningPool>().Where(spawningPool => spawningPool.AutoSpawnEnabled))
            {
                spawningPool.StopAutoSpawn();
            }
        }

        public void AddMonsterSpawn(MonsterSpawn spawn)
        {
            if (ContainsZaap)
                return;

            m_monsterSpawns.Add(spawn);
        }



        public void RemoveMonsterSpawn(MonsterSpawn spawn)
        {
            m_monsterSpawns.Remove(spawn);
        }

        public void RemoveMonsterSpawns(int monsterId)
        {
            m_monsterSpawns.RemoveAll(x => x.MonsterId == monsterId);
        }

        public void RemoveMonsterSpawns()
        {
            m_monsterSpawns.Clear();
        }

        public void AddMonsterDungeonSpawn(MonsterDungeonSpawn spawn)
        {
            if (ContainsZaap)
                return;

            var pool = m_spawningPools.FirstOrDefault(entry => entry is DungeonSpawningPool) as DungeonSpawningPool;

            if (pool == null)
                AddSpawningPool(pool = new DungeonSpawningPool(this));

            pool.AddSpawn(spawn);

            if (!pool.AutoSpawnEnabled)
                pool.StartAutoSpawn();
        }

        public void RemoveMonsterDungeonSpawn(MonsterDungeonSpawn spawn)
        {
            var pool = m_spawningPools.FirstOrDefault(entry => entry is DungeonSpawningPool) as DungeonSpawningPool;

            if (pool == null)
                return;

            pool.RemoveSpawn(spawn);

            if (pool.SpawnsCount == 0)
                pool.StopAutoSpawn();
        }

        public void AddMonsterStaticSpawn(MonsterStaticSpawn spawn)
        {
            if (ContainsZaap)
                return;

            var pool = m_spawningPools.FirstOrDefault(entry => entry is StaticSpawningPool) as StaticSpawningPool;

            if (pool == null)
                AddSpawningPool(pool = new StaticSpawningPool(this, StaticSpawningPool.StaticSpawnsInterval));

            pool.AddSpawn(spawn);

            if (!pool.AutoSpawnEnabled)
                pool.StartAutoSpawn();
        }

        public void RemoveMonsterStaticSpawn(MonsterStaticSpawn spawn)
        {
            var pool = m_spawningPools.FirstOrDefault(entry => entry is StaticSpawningPool) as StaticSpawningPool;

            if (pool == null)
                return;

            pool.RemoveSpawn(spawn);

            if (pool.SpawnsCount == 0)
                pool.StopAutoSpawn();
        }

        public MonsterGroup GenerateRandomMonsterGroup() => GenerateRandomMonsterGroup(SubArea.RollMonsterLengthLimit());

        public MonsterGroup GenerateRandomMonsterGroup(int minLength, int maxLength)
        {
            if (minLength == maxLength)
                GenerateRandomMonsterGroup(minLength);

            return GenerateRandomMonsterGroup(new AsyncRandom().Next(minLength, maxLength + 1));
        }

        public MonsterGroup GenerateRandomMonsterGroup(int length)
        {
            var rand = new AsyncRandom();

            if (MonsterSpawns.Count <= 0)
                return null;

            var freqSum = MonsterSpawns.Sum(entry => entry.Frequency);

            var group = new MonsterGroup(GetNextContextualId(), new ObjectPosition(this, GetRandomFreeCellAnyTimeWalkable(), GetRandomDirection()));

            for (var i = 0; i < length; i++)
            {
                var roll = rand.NextDouble(0, freqSum);
                var l = 0d;
                MonsterGrade monster = null;

                foreach (var spawn in MonsterSpawns)
                {
                    l += spawn.Frequency;

                    if (!(roll <= l))
                        continue;

                    monster = MonsterManager.Instance.GetMonsterGrade(spawn.MonsterId, SubArea.RollMonsterGrade(spawn.MinGrade, spawn.MaxGrade));

                    if (monster != null)
                        break;

                    /*if (CheckMonsterAI(monster))
                        break;*/
                }

                if (monster == null)
                    continue;

                group.AddMonster(new Monster(monster, group));
            }

            return @group.Count() <= 0 ? null : @group;
        }

        public MonsterGroup GenerateRandomMonsterGroup(MonsterGroup monsterGroup)
        {
            var group = new MonsterGroup(GetNextContextualId(), new ObjectPosition(this, GetRandomFreeCell(), GetRandomDirection()));

            foreach (var monster in monsterGroup.GetMonsters())
            {
                group.AddMonster(new Monster(monster.Grade, group));
            }

            return @group.Count() <= 0 ? null : @group;
        }

        /// <summary>
        /// Check the AI manage monster spells
        /// </summary>
        /// <param name="grade"></param>
        /// <returns></returns>
        private static bool CheckMonsterAI(MonsterGrade grade)
        {
            var categories = grade.Spells.Select(SpellIdentifier.GetSpellCategories);

            return
                categories.Any(
                    x =>
                    (x & SpellCategory.Damages) != 0 ||
                    x.HasFlag(SpellCategory.Healing));
        }

        public MonsterGrade NaniMonster;
        public MonsterGroup SpawnMonsterGroup(MonsterGrade monster, ObjectPosition position, bool Nani = false)
        {
            if (position.Map != this)
                throw new Exception("Try to spawn a monster group on the wrong map");

            var id = GetNextContextualId();

            var group = new MonsterGroup(id, position);

            group.AddMonster(new Monster(monster, group, Nani));

            Enter(group);

            if (Nani)
            {
                NaniMonster = monster;
            }

            return group;
        }

        public MonsterGroup SpawnMonsterGroup(IEnumerable<MonsterGrade> monsters, ObjectPosition position)
        {
            if (position.Map != this)
                throw new Exception("Try to spawn a monster group on the wrong map");

            var id = GetNextContextualId();

            var group = new MonsterGroup(id, position);

            foreach (var grade in monsters)
                group.AddMonster(new Monster(grade, group));

            Enter(group);

            return group;
        }

        public bool UnSpawnMonsterGroup(sbyte id)
        {
            var group = GetActor<MonsterGroup>(id);

            if (group == null)
                return false;

            Leave(group);
            group.Delete();

            return true;
        }

        public int GetMonsterSpawnsCount()
        {
            return GetActors<MonsterGroup>().Count();
        }

        public int GetMonsterSpawnsLimit()
        {
            return SubArea.SpawnsLimit;
        }

        private void MoveRandomlyActors()
        {
            var now = DateTime.Now;
            var processed = 0;
            var maxPerTick = Math.Max(1, AutoMoveActorMaxPerTick);

            foreach (var actor in Actors.Where(x => x is IAutoMovedEntity && ((IAutoMovedEntity)x).NextMoveDate <= now).ToArray())
            {
                if (processed >= maxPerTick)
                    break;

                if (actor is MonsterGroup)
                {
                    if (((MonsterGroup)actor).SpawningPool is StaticSpawningPool)
                        continue;
                }

                var autoMovedActor = (IAutoMovedEntity)actor;
                processed++;

                var circle = new Lozenge(1, 4);
                var dest = circle.GetCells(actor.Cell, this).
                    Where(entry => entry.Walkable && !entry.NonWalkableDuringRP && entry.MapChangeData == 0).RandomElementOrDefault();

                // no possible move :/
                if (dest == null)
                {
                    ScheduleNextAutoMove(autoMovedActor);
                    continue;
                }

                var pathfinder = new Pathfinder(CellsInfoProvider);
                var path = pathfinder.FindPathWithinMovementPoints(actor.Cell.Id, dest.Id, false, 4);

                if (!path.IsEmpty() && path.MPCost > 0)
                    actor.StartMove(path);

                ScheduleNextAutoMove(autoMovedActor);
            }

        }

        private static void ScheduleNextAutoMove(IAutoMovedEntity actor)
        {
            actor.NextMoveDate =
                DateTime.Now + TimeSpan.FromSeconds(new AsyncRandom().Next(AutoMoveActorMinInverval,
                    AutoMoveActorMaxInverval + 1));
        }
        #endregion

        #region Triggers

        public void AddTrigger(CellTrigger trigger)
        {
            if (!m_cellsTriggers.ContainsKey(trigger.Position.Cell))
                m_cellsTriggers.Add(trigger.Position.Cell, new List<CellTrigger>());

            m_cellsTriggers[trigger.Position.Cell].Add(trigger);
        }

        public void RemoveTrigger(CellTrigger trigger)
        {
            if (!m_cellsTriggers.ContainsKey(trigger.Position.Cell))
                return;

            m_cellsTriggers[trigger.Position.Cell].Remove(trigger);
        }

        public void RemoveTriggers(Cell cell)
        {
            if (!m_cellsTriggers.ContainsKey(cell))
                return;

            m_cellsTriggers[cell].Clear();

        }

        public IEnumerable<CellTrigger> GetTriggers(Cell cell)
        {
            if (!m_cellsTriggers.ContainsKey(cell))
                return Enumerable.Empty<CellTrigger>();


            return m_cellsTriggers[cell];
        }

        public IEnumerable<CellTrigger> GetTriggers()
        {
            return m_cellsTriggers.Values.SelectMany(x => x);
        }


        public bool ExecuteTrigger(CellTriggerType triggerType, Cell cell, Character character)
        {
            bool applied = false;

            foreach (var trigger in GetTriggers(cell))
            {
                if (trigger.TriggerType == triggerType)
                {
                    trigger.Apply(character);
                    applied = true;
                }
            }

            return applied;
        }

        #endregion

        #region Fights

        public ReadOnlyCollection<IFight> Fights => m_fights.AsReadOnly();

        public short GetFightCount() => (short)m_fights.Count;

        public void AddFight(IFight fight)
        {
            if (fight.Map != this)
                return;

            m_fights.Add(fight);

            ContextRoleplayHandler.SendMapFightCountMessage(Clients, (short)m_fights.Count);

            OnFightCreated(fight);
        }

        public void RemoveFight(IFight fight)
        {
            m_fights.Remove(fight);

            ContextRoleplayHandler.SendMapFightCountMessage(Clients, (short)m_fights.Count);

            OnFightRemoved(fight);
        }

        public Cell[] BlueFightCells
        {
            get { return m_bluePlacement; }
            set { m_bluePlacement = value; }
        }
        public Cell[] RedFightCells
        {
            get { return m_redPlacement; }
            set { m_redPlacement = value; }
        }

        public Cell[] GetBlueFightPlacement() => m_bluePlacement == null ? new Cell[0] : m_bluePlacement;

        public Cell[] GetRedFightPlacement() => m_redPlacement == null ? new Cell[0] : m_redPlacement;

        #endregion

        #region Enter/Leave

        public void Enter(RolePlayActor actor)
        {

            if (m_actors.Contains(actor))
            {
                logger.Error("Map already contains actor {0}", actor);
                Leave(actor);
            }

            if (m_actorsMap.ContainsKey(actor.Id))
            {
                logger.Error("Map already contains actor {0}", actor.Id);
                Leave(actor.Id);
            }

            m_actors.Add(actor);
            m_actorsMap.TryAdd(actor.Id, actor);

            OnActorEnter(actor);
            if (actor is Character && !(actor is BotCharacter))
            {
                var character = actor as Character;
                if (!Clients.Contains(character.Client))
                {
                    Clients.Add(character.Client);
                }

                if (IsInstantiated)
                    character.SendServerMessage("Cette carte est soumise à une instance temporelle, Xélor vous restreind le fait de pouvoir intéragir avec d'autres joueurs !");

                // DEBUG: Log character look to diagnose color crash
                var look = character.Look.GetEntityLook();
                var colorsStr = string.Join(",", look.IndexedColors.Select(c => c.ToString("X8")));
                logger.Warn("[DEBUG LOOK] Character {0} entering map {1}. EntityLook: Bones={2}, Skins=[{3}], Colors=[{4}], Scales=[{5}]",
                    character.Name, Id, look.BonesId,
                    string.Join(",", look.Skins),
                    colorsStr,
                    string.Join(",", look.Scales));
            }

            // OnActorEnter already notifies other clients. The entering client receives actors
            // through MapComplementaryInformations after it requests map data.
        }

        public void Leave(RolePlayActor actor)
        {
            if (!m_actors.Remove(actor))
                return;

            RolePlayActor removedActor;
            if (m_actorsMap.TryRemove(actor.Id, out removedActor))
            {
                if (removedActor != actor)
                    logger.Error("Did not removed the expected actor !!");
                // todo : manage this errors better ..
            }

            OnActorLeave(actor);
            if (actor is Character && !(actor is BotCharacter))
            {
                if (Clients.Contains((actor as Character).Client))
                {
                    Clients.Remove((actor as Character).Client);
                }
            }
        }

        public void Leave(int actorId)
        {
            RolePlayActor removedActor;
            if (m_actorsMap.TryRemove(actorId, out removedActor) && m_actors.Remove(removedActor))
            {
                OnActorLeave(removedActor);
            }
        }

        public void Enter(WorldObjectItem objectItem)
        {
            //#if DEBUG

            //            if (WorldServer.Instance.IsInitialized)
            //                Area.EnsureContext();

            //#endif

            if (m_objectItems.Contains(objectItem))
            {
                logger.Error("Map already contains objectItem {0}", objectItem.Item.Id);
                Leave(objectItem);
            }

            if (IsObjectItemOnCell(objectItem.Cell.Id))
            {
                logger.Error("Cannot add {0} to the map, Cell {1} already occupied", objectItem, objectItem.Cell.Id);
                return;
            }

            m_objectItems.Add(objectItem);

            OnObjectItemEnter(objectItem);
        }

        public void Leave(WorldObjectItem objectItem)
        {
            //#if DEBUG

            //            if (WorldServer.Instance.IsInitialized)
            //                Area.EnsureContext();

            //#endif

            if (m_objectItems.Remove(objectItem))
            {
                OnObjectItemLeave(objectItem);
            }
        }

        public void Refresh(RolePlayActor actor)
        {
            //#if DEBUG

            //            if (WorldServer.Instance.IsInitialized)
            //                Area.EnsureContext();

            //#endif

            if (IsActor(actor))
                ForEach(x =>
                {
                    if (actor.CanBeSee(x))
                        ContextRoleplayHandler.SendGameRolePlayShowActorMessage(x.Client, x, actor);
                    else
                        ContextHandler.SendGameContextRemoveElementMessage(x.Client, actor);
                });
        }

        void CleanObjets()
        {
            foreach (var item in m_objectItems.Where(x => (DateTime.Now - x.SpawnDate).TotalMinutes >= 5).ToArray())
            {
                Leave(item);
            }
        }

        void OnObjectEnter(WorldObjectItem objectItem)
        {
            ForEach(x =>
            {
                ContextRoleplayHandler.SendObjectGroundAddedMessage(x.Client, objectItem);
            });

            if (DroppedItemsCleaner == null)
                DroppedItemsCleaner = Area.CallPeriodically(30000, CleanObjets);
        }

        void OnObjectLeave(WorldObjectItem objectItem)
        {
            ForEach(x =>
            {
                ContextRoleplayHandler.SendObjectGroundRemovedMessage(x.Client, objectItem);
            });

            if (DroppedItemsCleaner == null || IsAnyDroppedItems())
                return;

            DroppedItemsCleaner.Dispose();
            DroppedItemsCleaner = null;
        }

        void OnEnter(RolePlayActor actor)
        {
            var character = actor as Character;

            if (character != null)
            {
                if (character.UserGroup.Id < 2 && (Id == 88212759 || Id == 84675329)) character.TogglePvPMode(true);
                Clients.Add(character.Client);
            }
            // if the actor change from area we notify it
            if (actor.HasChangedZone())
                Area.Enter(actor);

            actor.StartMoving += OnActorStartMoving;
            actor.StopMoving += OnActorStopMoving;



            if (actor is TaxCollectorNpc)
            {
                if (TaxCollector != null)
                {
                    logger.Error("There is already a Tax Collector on that map ({0}).", Id);
                    Leave(actor);
                    return;
                }
                TaxCollector = (TaxCollectorNpc)actor;
            }
            if (actor is IAutoMovedEntity)
            {
                ScheduleNextAutoMove((IAutoMovedEntity)actor);

                // if the timer wasn't active (=no actors)
                if (m_autoMoveTimer == null) // call every (max+min)/2/10 to have an average 5% accuracy
                    m_autoMoveTimer = Area.CallPeriodically((AutoMoveActorMaxInverval + AutoMoveActorMinInverval) / 20 * 1000,
                        MoveRandomlyActors);
            }

            actor.OnEnterMap(this);

            if (character != null && !(character is BotCharacter))
                PopulationManager.Instance.OnCharacterEnteredMap(character, this);

            ForEach(x =>
            {
                if (character != null && ReferenceEquals(x, character))
                    return;

                if (actor.CanBeSee(x))
                    ContextRoleplayHandler.SendGameRolePlayShowActorMessage(x.Client, x, actor);
            });
        }

        void OnLeave(RolePlayActor actor)
        {
            var character = actor as Character;
            if (character != null)
                Clients.Remove(character.Client);

            if (actor == TaxCollector)
            {
                TaxCollector = null;
            }

            // if the actor will change of area we notify it
            if (actor.IsGonnaChangeZone())
                Area.Leave(actor);

            actor.StartMoving -= OnActorStartMoving;
            actor.StopMoving -= OnActorStopMoving;



            ContextHandler.SendGameContextRemoveElementMessage(Clients, actor);

            if (actor is IContextDependant)
                FreeContextualId(actor.Id);

            if (m_autoMoveTimer != null && !Actors.OfType<Character>().Any())
            {
                m_autoMoveTimer.Dispose();
                m_autoMoveTimer = null;
            }

            actor.OnLeaveMap(this);

            if (character != null)
                PopulationManager.Instance.OnCharacterLeftMap(character, this);
        }

        #endregion

        #region Actor Actions

        void OnActorStartMoving(ContextActor actor, Path path)
        {
            var movementsKey = path.GetServerPathKeys();

            var i = 0;
            var stop = false;

            foreach (var cell in path.GetPath())
            {
                if (stop)
                    continue;

                i++;
                foreach (var trigger in GetTriggers(cell))
                {
                    if (trigger.TriggerType == CellTriggerType.MOVE_ON)
                        stop = true;
                }
            }

            path.CutPath(i);
            movementsKey = path.GetServerPathKeys();

            // Optimisation performance: pour les adventurers, envoyer au propriétaire + clients proches
            var targetClients = Clients;
            if (actor is BotCharacter bot && bot.Owner != null)
            {
                // Le propriétaire voit toujours le mouvement de son adventurer
                var adventurerClients = new WorldClientCollection(bot.Owner.Client);

                // Ajouter les autres joueurs proches pour qu'ils voient aussi le adventurer bouger
                foreach (var character in GetAllCharacters().Where(character => !(character is BotCharacter)))
                {
                    if (character.Client != bot.Owner.Client && character.Client != null)
                    {
                        // Calculer la distance entre le joueur et le adventurer
                        var distance = MapPoint.GetPoint(character.Cell).DistanceTo(MapPoint.GetPoint(actor.Cell));
                        if (distance <= 10) // Visible dans un rayon de 10 cellules
                        {
                            adventurerClients.Add(character.Client);
                        }
                    }
                }

                targetClients = adventurerClients;
            }

            if (path.Walk)
                ContextHandler.SendGameCautiousMapMovementMessage(targetClients, movementsKey, actor);
            else
                ContextHandler.SendGameMapMovementMessage(targetClients, movementsKey, actor);

            // Optimisation: regrouper les BasicNoOperationMessage pour éviter le spam
            // Utiliser un délai pour regrouper les messages multiples
            if (!(actor is BotCharacter))
            {
                ScheduleBatchedNoOperationMessage();
            }

            actor.IsInMovement = true;
            actor.LastEmoteUsed = null;

            var characterActor = actor as Character;
            if (characterActor == null)
                return;
        }

        private static readonly Dictionary<int, System.Threading.Timer> _pendingNoOpMessages = new Dictionary<int, System.Threading.Timer>();
        private static readonly object _noOpLock = new object();

        private void ScheduleBatchedNoOperationMessage()
        {
            lock (_noOpLock)
            {
                // Annuler le timer précédent s'il existe
                if (_pendingNoOpMessages.TryGetValue(Id, out var existingTimer))
                {
                    existingTimer.Dispose();
                }

                // Programmer un nouveau message avec un délai de 100ms
                _pendingNoOpMessages[Id] = new System.Threading.Timer(_ =>
                {
                    try
                    {
                        BasicHandler.SendBasicNoOperationMessage(Clients);
                        lock (_noOpLock)
                        {
                            _pendingNoOpMessages.Remove(Id);
                        }
                    }
                    catch (Exception)
                    {
                        // Log silencieux pour éviter le spam de logs
                    }
                }, null, 100, System.Threading.Timeout.Infinite);
            }
        }

        private void OnActorStopMoving(ContextActor actor, Path path, bool canceled)
        {
            actor.IsInMovement = false;

            if (canceled)
                return;

            if (actor is BotCharacter)
                return;

            var character = actor as Character;
            if (character == null)
                return;

            var objectItem = GetObjectItem(actor.Cell.Id);

            if (objectItem != null)
                character.GetDroppedItem(objectItem);

            if (ExecuteTrigger(CellTriggerType.END_MOVE_ON, actor.Cell, character) || ExecuteTrigger(CellTriggerType.MOVE_ON, actor.Cell, character))
                return;
        }

        #endregion

        #region Gets

        private readonly WorldClientCollection m_clients = new WorldClientCollection();

        /// <summary>
        /// Do not modify, just read
        /// </summary>
        public WorldClientCollection Clients
        {
            get { return GetAllCharacters().Where(character => !(character is BotCharacter)).ToClients(); }
        }

        public IEnumerable<Character> GetAllCharacters()
        {
            return GetActors<Character>();
        }

        public void ForEach(Action<Character> action)
        {
            // Use a HashSet to track processed clients and avoid duplicate actions
            // (e.g., BotCharacter shares the same Client as its Owner)
            var processedClients = new HashSet<WorldClient>();
            var Characters = GetAllCharacters().Where(character => !(character is BotCharacter)).ToList();
            foreach (var character in Characters)
            {
                try
                {
                    // Skip if we already processed this client (to avoid duplicates)
                    if (character.Client != null && !processedClients.Add(character.Client))
                        continue;

                    action(character);
                }
                catch (Exception ex)
                {
                    logger.Error(ex, "Error while executing action on character");
                }
            }
        }

        public int GetNextContextualId()
        {
            lock (m_contextualIds)
            {
                return m_contextualIds.Pop();
            }
        }

        public void FreeContextualId(int id)
        {
            lock (m_contextualIds)
            {
                m_contextualIds.Push(id);
            }
        }

        public bool IsActor(int id)
        {
            return m_actorsMap.ContainsKey(id);
        }

        public bool IsActor(RolePlayActor actor)
        {
            return IsActor(actor.Id);
        }

        public bool IsCellFreeActor(FightActor actorOfFight, short cell)
        {
            return actorOfFight.Fight.Fighters.All(x => x.Position.Point.CellId != cell);
        }

        public bool IsCellFree(short cell)
        {
            return Objects.All(x => x.Cell.Id != cell);
        }

        public bool IsCellFree(short cell, WorldObject exclude)
        {
            return exclude != null && Objects.All(x => x == exclude || x.Cell.Id != cell);
        }

        public bool IsObjectItemOnCell(short cell)
        {
            return m_objectItems.Any(x => x.Cell.Id == cell);
        }

        public T GetActor<T>(int id)
            where T : RolePlayActor
        {
            RolePlayActor actor;
            if (m_actorsMap.TryGetValue(id, out actor))
                return actor as T;

            return null;
        }

        public T GetActor<T>(Predicate<T> predicate)
            where T : RolePlayActor
        {
            return m_actors.OfType<T>().FirstOrDefault(entry => predicate(entry));
        }

        public IEnumerable<T> GetActors<T>()
        {
            return m_actors.OfType<T>();
        }

        public IEnumerable<T> GetActors<T>(Predicate<T> predicate)
        {
            return m_actors.OfType<T>().Where(entry => predicate(entry));
        }

        public IEnumerable<WorldObjectItem> GetObjectItems()
        {
            return m_objectItems;
        }

        public WorldObjectItem GetObjectItem(short cell)
        {
            return GetObjectItems().FirstOrDefault(x => x.Cell.Id == cell);
        }

        public IEnumerable<WorldObjectItem> GetObjectItems(Predicate<WorldObjectItem> predicate)
        {
            return m_objectItems.Where(entry => predicate(entry));
        }

        public Cell GetCell(int id)
        {
            return Cells[id];
        }

        public Cell GetCell(int x, int y)
        {
            return Cells[MapPoint.CoordToCellId(x, y)];
        }

        public Cell GetCell(Point pos)
        {
            return GetCell(pos.X, pos.Y);
        }

        public Cell GetRandomWalkableCell(Predicate<Cell> predicate)
        {
            var cells = Cells.Where(x => x.Walkable && predicate(x));
            if (cells.Count() < 1)
            {
                cells = Cells.Where(x => x.Walkable);
            }
            return cells.Shuffle().FirstOrDefault();
        }

        public Cell GetFirstFreeCellInDirectionNear(FightActor actor, Cell goal)
        {
            var positiongoal = new MapPoint(goal);
            var cells = positiongoal.GetCellsInLine(actor.Position.Point).FirstOrDefault(x => actor.Map.IsCellWalkable(actor.Map.GetCell(x.CellId)) && x.CellId != positiongoal.CellId && actor.Fight.Fighters.All(y => y.Position.Point.CellId != x.CellId));

            if (cells != null)
                return GetCell(cells.CellId);

            return actor.Cell;
        }

        public IEnumerable<MapObstacle> GetMapObstacles()
        {
            var mapObstacles = new List<MapObstacle>();

            // A teleport trigger must be reachable.  Some map data marks the
            // decorative cell as non-walkable, so advertise it as open to the
            // client and let the movement trigger handle the teleport.
            foreach (var trigger in GetTriggers().Where(x => x is TeleportTrigger))
            {
                var teleport = (TeleportTrigger)trigger;
                if (!teleport.IsAvailable)
                    continue;

                mapObstacles.Add(new MapObstacle((ushort)trigger.Position.Cell.Id,
                    (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED));
            }

            // Decorative suns and doors are often marked as blocked in the map
            // data. Open their cells for pathfinding; the map change still waits
            // for GameMapMovementConfirmMessage at the destination cell.
            foreach (var skill in GetInteractiveObjects()
                .SelectMany(x => x.GetSkills())
                .OfType<SkillTeleport>()
                .Where(x => x.SkillTemplate.Id == (int)SkillTemplateEnum.POINT_OUT_AN_EXIT &&
                            string.IsNullOrEmpty(x.ItemsParameter)))
            {
                mapObstacles.Add(new MapObstacle((ushort)skill.InteractiveObject.Position.Cell.Id,
                    (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED));
            }

            foreach (var trigger in GetTriggers().Where(x => x is AnimateTrigger))
            {
                mapObstacles.AddRange(((AnimateTrigger)trigger).Obstacles);
            }

            foreach (var skill in GetInteractiveObjects().SelectMany(x => x.GetSkills()).Where(skill => skill is SkillAnimate))
            {
                mapObstacles.AddRange(((SkillAnimate)skill).Obstacles);
            }

            return mapObstacles.OrderByDescending(x => x.State == (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED).DistinctBy(x => x.ObstacleCellId).ToList();
        }

        public void ActivateInteractiveObjectForASpecificPlayer(Character character, int interactiveId)
        {
            var interactive = GetInteractiveObject(interactiveId);

            if (interactive == null)
                return;

            if (!interactive.CharacterCanSee.Contains(character))
                interactive.CharacterCanSee.Add(character);

            interactive.SetInteractiveState(InteractiveStateEnum.STATE_ACTIVATED);
            InteractiveHandler.SendInteractiveElementUpdatedMessage(character.Client, character, interactive);
        }

        public void DisableActivateStateInteractiveObjectForASpecificPlayer(Character character, int interactiveId)
        {
            var interactive = GetInteractiveObject(interactiveId);

            if (interactive == null)
                return;

            interactive.SetInteractiveState(InteractiveStateEnum.STATE_NORMAL);
            InteractiveHandler.SendInteractiveElementUpdatedMessage(character.Client, character, interactive);
        }

        public void MoveCharactersToWalkableCell()
        {
            foreach (var character in GetAllCharacters())
            {
                if (IsCellWalkable(character.Cell))
                    continue;

                var cell = GetCell(character.Position.Point.GetCellInDirection(DirectionsEnum.DIRECTION_SOUTH_WEST, 1).CellId);

                if (!cell.Walkable)
                {
                    var adjacents = character.Position.Point.GetAdjacentCells(entry => GetCell(entry).Walkable).ToArray();

                    if (adjacents.Length == 0)
                        cell = GetFirstFreeCellNearMiddle();

                    cell = GetCell(adjacents[0].CellId);
                }

                character.Teleport(this, cell);
            }
        }

        public bool IsCellWalkable(Cell cell)
        {
            return cell.Walkable || GetMapObstacles().Any(x => x.ObstacleCellId == cell.Id && x.State == (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED);
        }

        public InteractiveObject GetInteractiveObject(int id)
        {
            return !m_interactives.ContainsKey(id) ? null : m_interactives[id];
        }

        public InteractiveObject GetInteractiveObjectByElementId(int elementId, int skillId = 0)
        {
            var matches = m_interactives.Values.Where(entry =>
                entry.ElementId == elementId ||
                entry.GraphicalElementId == elementId ||
                entry.Id == elementId).ToArray();

            if (matches.Length == 0)
                return null;

            if (matches.Length == 1)
                return matches[0];

            if (skillId != 0)
            {
                var matchBySkill = matches.Where(entry => entry.GetSkill(skillId) != null).ToArray();

                if (matchBySkill.Length == 1)
                    return matchBySkill[0];

                if (matchBySkill.Length > 1)
                {
                    logger.Warn("Interactive element {0} is duplicated on map {1} and skill {2} matches {3} spawns. Using spawn {4}.",
                        elementId, Id, skillId, matchBySkill.Length, matchBySkill.OrderBy(entry => entry.Id).First().Id);
                    return matchBySkill.OrderBy(entry => entry.Id).First();
                }
            }

            var fallback = matches.OrderBy(entry => entry.Id).First();
            logger.Warn("Interactive element {0} is duplicated on map {1} and skill {2} did not disambiguate it. Using spawn {3}.",
                elementId, Id, skillId, fallback.Id);
            return fallback;
        }

        public IEnumerable<InteractiveObject> GetInteractiveObjects()
        {
            return m_interactives.Values;
        }

        public ObjectPosition GetRandomFreePosition(bool actorFree = false)
        {
            return new ObjectPosition(this, GetRandomFreeCell(actorFree), GetRandomDirection());
        }

        public DirectionsEnum GetRandomDirection()
        {
            var array = Enum.GetValues(typeof(DirectionsEnum));
            var rand = new AsyncRandom();

            return (DirectionsEnum)array.GetValue(rand.Next(0, array.Length));
        }

        public Cell GetRandomFreeCell(bool actorFree = false, bool nearMiddle = false)
        {
            var rand = new AsyncRandom();

            if (!actorFree)
                return m_freeCells[rand.Next(0, m_freeCells.Length)];

            var excludedCells = GetActors<RolePlayActor>().Select(entry => entry.Cell.Id);
            var cells = m_freeCells.Where(entry => !excludedCells.Contains(entry.Id)).ToArray();

            return cells[rand.Next(0, cells.Length)];
        }

        public Cell GetRandomFreeCellAnyTimeWalkable(bool actorFree = false, bool nearMiddle = false)
        {
            var rand = new AsyncRandom();
            var selection = m_freeCells.Where(x => !x.NonWalkableDuringFight && !x.NonWalkableDuringRP && x.Walkable);

            if (!actorFree)
                return selection.ElementAt(rand.Next(0, selection.Count()));

            var excludedCells = GetActors<RolePlayActor>().Select(entry => entry.Cell.Id);
            var cells = selection.Where(entry => !excludedCells.Contains(entry.Id)).ToArray();

            return cells[rand.Next(0, cells.Length)];
        }

        public Cell GetFirstFreeCellNearMiddle()
        {
            return m_freeCells.FirstOrDefault();
        }

        public Cell GetRandomAdjacentFreeCell(MapPoint cell, bool actorFree = false)
        {
            if (actorFree)
            {
                var excludedCells = GetActors<RolePlayActor>().Select(entry => entry.Cell.Id);
                var cells = cell.GetAdjacentCells(entry => CellsInfoProvider.IsCellWalkable(entry) && !excludedCells.Contains(entry));

                var pt = cells.RandomElementOrDefault();

                return pt != null ? Cells[pt.CellId] : null;
            }
            else
            {
                var cells = cell.GetAdjacentCells(CellsInfoProvider.IsCellWalkable);

                var pt = cells.RandomElementOrDefault();

                return pt != null ? Cells[pt.CellId] : null;
            }
        }

        public bool IsDungeon()
        {
            return SpawningPools.Any(x => x is DungeonSpawningPool) ||
                   DungeonManager.Instance.IsDungeonMap(Id);
        }

        #region Neighbors

        public Map GetNeighbouringMap(MapNeighbour mapNeighbour)
        {
            switch (mapNeighbour)
            {
                case MapNeighbour.Top:
                    return TopNeighbour;
                case MapNeighbour.Bottom:
                    return BottomNeighbour;
                case MapNeighbour.Right:
                    return RightNeighbour;
                case MapNeighbour.Left:
                    return LeftNeighbour;
                default:
                    throw new ArgumentException("mapNeighbour");
            }
        }

        public MapNeighbour GetClientMapRelativePosition(int mapid)
        {
            return !m_clientMapsAround.ContainsKey(mapid) ? MapNeighbour.None : m_clientMapsAround[mapid];
        }

        /// <summary>
        ///   Calculate which cell our character should walk on once map changed. Returns 0 if not found
        /// </summary>
        public short GetCellAfterChangeMap(short currentCell, MapNeighbour mapneighbour)
        {
            switch (mapneighbour)
            {
                case MapNeighbour.Top:
                    return Record.TopNeighbourCellId ?? (short)(currentCell + 532);
                case MapNeighbour.Bottom:
                    return Record.BottomNeighbourCellId ?? (short)(currentCell - 532);
                case MapNeighbour.Right:
                    return Record.RightNeighbourCellId ?? (short)(currentCell - 13);
                case MapNeighbour.Left:
                    return Record.LeftNeighbourCellId ?? (short)(currentCell + 13);
                default:
                    return 0;
            }
        }

        #endregion

        #endregion

        public bool Equals(Map other)
        {
            if (ReferenceEquals(null, other))
                return false;

            return ReferenceEquals(this, other) || Equals(other.Id, Id);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            return obj.GetType() == typeof(Map) && Equals((Map)obj);
        }

        public override int GetHashCode()
        {
            return (Record != null ? Record.GetHashCode() : 0);
        }

        public static bool operator ==(Map left, Map right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(Map left, Map right)
        {
            return !Equals(left, right);
        }

        #region Network

        private static void InitializeValidators()
        {
            // for later
        }

        #region MapComplementaryInformationsDataMessage
        public bool HasSentCIDM
        {
            get;
            set;
        }

        /// <summary>
        /// Pushes the start cells of the map to the clients already standing on it. Sent when a
        /// layout rotation moves the fight zones, so the fight-position overlay follows the server
        /// without a map reload.
        /// </summary>
        public void SendFightStartPositionsUpdateMessage()
        {
            Clients.Send(new MapFightStartPositionsUpdateMessage(Id, new FightStartingPositions(
                GetBlueFightPlacement().Select(x => (ushort)x.Id).ToArray(),
                GetRedFightPlacement().Select(x => (ushort)x.Id).ToArray())));
        }

        public MapComplementaryInformationsDataMessage GetMapComplementaryInformationsDataMessage(Character character)
        {
            var visibleActors = m_actors.Where(entry => entry.CanBeSee(character)).ToArray();
            var actors = visibleActors
                .Select(entry => entry.GetGameContextActorInformations(character) as GameRolePlayActorInformations)
                .Where(entry => entry != null)
                .ToArray();
            var interractives = m_interactives
                .Where(entry => entry.Value.CanBeSee(character))
                .Select(entry => entry.Value.GetInteractiveElementWithBonus(character))
                .ToArray();
            var statedElements = m_interactives
                .Where(entry => entry.Value.CanBeSee(character))
                .Where(entry => entry.Value.Animated)
                .Select(entry => entry.Value.GetStatedElement())
                .ToArray();
            var obstacles = GetMapObstacles().ToArray();
            var fights = m_fights.Where(entry => entry.BladesVisible).Select(entry => entry.GetFightCommonInformations()).ToArray();
            var fightStartingPositions = new FightStartingPositions(
                GetBlueFightPlacement().Select(x => (ushort)x.Id).ToArray(),
                GetRedFightPlacement().Select(x => (ushort)x.Id).ToArray());

            LogMapComplementaryDebug(character, actors, interractives, statedElements, obstacles, fights);

            try
            {
                if (HavenBagManager.Instance.IsHavenBagMap(Record.Id))
                {
                    var mcifihm = new MapComplementaryInformationsDataInHavenBagMessage(
                    (ushort)SubArea.Id,
                    Id,
                    new HouseInformations[0],
                    actors,
                    interractives,
                    statedElements,
                    obstacles,
                    fights,
                    false,
                    fightStartingPositions,
                    HavenBagManager.Instance.GetHavenBagOwner(character).GetCharacterMinimalInformations(),
                    HavenBagManager.Instance.GetHavenBagTheme(character),
                    HavenBagManager.Instance.GetHavenBagRoomId(character),
                    HavenBagManager.Instance.GetHavenBagMaxRoom(character));

                    return mcifihm;
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Cannot build haven bag map complementary data; falling back to regular map data");
                return new MapComplementaryInformationsWithCoordsMessage(
                (ushort)SubArea.Id,
                Id,
                HouseManager.Instance.GetMapHouses(this),
                actors,
                interractives,
                statedElements,
                obstacles,
                fights,
                false,
                fightStartingPositions,
                (short)Position.X,
                (short)Position.Y);
            }

            return new MapComplementaryInformationsWithCoordsMessage(
                (ushort)SubArea.Id,
                Id,
                HouseManager.Instance.GetMapHouses(this),
                actors,
                interractives,
                statedElements,
                obstacles,
                fights,
                false,
                fightStartingPositions,
                (short)Position.X,
                (short)Position.Y);
        }

        private void LogMapComplementaryDebug(Character character, GameRolePlayActorInformations[] actors, InteractiveElement[] interactives, StatedElement[] statedElements, MapObstacle[] obstacles, FightCommonInformations[] fights)
        {
            var actorDetails = string.Join(" | ", actors.Select(DescribeMapComplementaryActor).ToArray());
            var interactiveDetails = string.Join(" | ", interactives.Select(entry => string.Format("{0}:type={1}:enabled={2}:disabled={3}:onMap={4}",
                entry.ElementId,
                entry.ElementTypeId,
                entry.EnabledSkills != null ? entry.EnabledSkills.Length : 0,
                entry.DisabledSkills != null ? entry.DisabledSkills.Length : 0,
                entry.OnCurrentMap)).ToArray());

            logger.Warn("[MAP-COMP-DEBUG] Map {0} char={1} cell={2} actors={3} [{4}] interactives={5} [{6}] stated={7} obstacles={8} fights={9}",
                Id,
                character != null ? character.Name : "<null>",
                character != null && character.Cell != null ? character.Cell.Id.ToString() : "<null>",
                actors.Length,
                actorDetails,
                interactives.Length,
                interactiveDetails,
                statedElements.Length,
                obstacles.Length,
                fights.Length);
        }

        private static string DescribeMapComplementaryActor(GameRolePlayActorInformations actor)
        {
            var look = actor.Look;
            var disposition = actor.Disposition;
            var npc = actor as GameRolePlayNpcInformations;
            var monsterGroup = actor as GameRolePlayGroupMonsterInformations;
            var monsterDetails = "";
            if (monsterGroup != null && monsterGroup.StaticInfos != null && monsterGroup.StaticInfos.MainCreatureLightInfos != null)
            {
                var underlings = monsterGroup.StaticInfos.Underlings != null
                    ? string.Join(",", monsterGroup.StaticInfos.Underlings.Select(x => x.GenericId.ToString()).ToArray())
                    : "";
                monsterDetails = string.Format(":monster={0}:grade={1}:level={2}:underlings=[{3}]",
                    monsterGroup.StaticInfos.MainCreatureLightInfos.GenericId,
                    monsterGroup.StaticInfos.MainCreatureLightInfos.Grade,
                    monsterGroup.StaticInfos.MainCreatureLightInfos.Level,
                    underlings);
            }

            return string.Format("{0}:ctx={1}:npc={2}{3}:cell={4}:bones={5}:skins=[{6}]:scales=[{7}]",
                actor.GetType().Name,
                actor.ContextualId,
                npc != null ? npc.NpcId.ToString() : "-",
                monsterDetails,
                disposition != null ? disposition.CellId.ToString() : "<null>",
                look != null ? look.BonesId.ToString() : "<null>",
                look != null && look.Skins != null ? string.Join(",", look.Skins.Select(x => x.ToString()).ToArray()) : "",
                look != null && look.Scales != null ? string.Join(",", look.Scales.Select(x => x.ToString()).ToArray()) : "");
        }

        #endregion

        #endregion

        public bool IsMerchantLimitReached()
        {
            return m_actors.OfType<Merchant>().Count(x => !x.IsBagEmpty()) >= MaxMerchantsPerMap;
        }

        public bool ToggleMute()
        {
            return IsMuted = !IsMuted;
        }

        public bool IsAnyDroppedItems()
        {
            return m_objectItems.Any();
        }

        /// <summary>
        /// Nettoie les ressources de la carte, y compris les timers de BasicNoOperationMessage
        /// </summary>
        public void CleanupResources()
        {
            lock (_noOpLock)
            {
                if (_pendingNoOpMessages.TryGetValue(Id, out var timer))
                {
                    timer.Dispose();
                    _pendingNoOpMessages.Remove(Id);
                }
            }
        }
    }

    public class MapCellsInformationProvider : ICellsInformationProvider
    {
        public MapCellsInformationProvider(Map map)
        {
            Map = map;
        }

        public Map Map
        {
            get;
        }

        public bool IsCellWalkable(short cell)
        {
            return Map.IsCellWalkable(Map.Cells[cell]) && !Map.Cells[cell].NonWalkableDuringRP;
        }

        public CellInformation GetCellInformation(short cell)
        {
            return new CellInformation(Map.Cells[cell], IsCellWalkable(cell));
        }
    }
}

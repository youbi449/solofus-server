using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Timers;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Population.Activities;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Lightweight AI entity that appears as a real player character on maps.
    /// Extends Humanoid (not Character) to avoid inventory, spells, DB overhead.
    /// Uses MonsterGroup-style instant movement (server-side teleport + client-side animation).
    /// Visible by all players, non-interactible, purely decorative.
    /// </summary>
    public class PopulationCharacter : Humanoid
    {
        private static int s_idCounter = 200000000;
        private static ushort s_fightRequestTokenCounter = 1;
        private static readonly object s_idLock = new object();
        private IPopulationActivity m_currentActivity;
        private readonly Queue<string> m_recentGatherTargets = new Queue<string>();
        private TimedTimerEntry m_moveCompletionTimer;
        private TimedTimerEntry m_mapTransitionTimer;

        public PopulationCharacter(string name, ActorLook look, SexTypeEnum sex,
            ushort level, sbyte breedId, ObjectPosition position, ElementType preferredElement = ElementType.Neutral,
            string guildName = null, int paletteIndex = 0, int headSkinIndex = 0)
            : this(AllocateId(), name, look, sex, level, breedId, position, preferredElement, guildName, paletteIndex, headSkinIndex)
        {
        }

        internal PopulationCharacter(int id, string name, ActorLook look, SexTypeEnum sex,
            ushort level, sbyte breedId, ObjectPosition position, ElementType preferredElement,
            string guildName, int paletteIndex, int headSkinIndex)
        {
            Id = id;
            lock (s_idLock)
            {
                FightRequestToken = s_fightRequestTokenCounter++;
                if (s_fightRequestTokenCounter == 0)
                    s_fightRequestTokenCounter = 1;
            }

            Name = name;
            Look = look;
            Sex = sex;
            Level = level;
            BreedId = breedId;
            PreferredElement = preferredElement;
            Position = position;
            GuildName = guildName;
            PaletteIndex = paletteIndex;
            HeadSkinIndex = headSkinIndex;

            PopulationManager.Instance.ScheduleNextMove(this);
            LastMoveDate = DateTime.MinValue;
        }

        internal static int AllocateId()
        {
            lock (s_idLock)
                return s_idCounter--;
        }

        public static PopulationCharacter FromGhost(PopulationGhost ghost, Map map)
        {
            if (ghost == null || map == null)
                return null;

            var look = PopulationLookPool.GetOrCreate(ghost);
            if (look == null)
                return null;

            var cell = map.Cells != null && ghost.CellId >= 0 && ghost.CellId < map.Cells.Length
                ? map.Cells[ghost.CellId]
                : map.GetRandomFreeCell();
            if (cell == null)
                return null;

            var position = new ObjectPosition(map, cell.Id, ghost.Direction);
            var character = new PopulationCharacter(
                ghost.Id,
                ghost.Name,
                look,
                ghost.Sex,
                ghost.Level,
                ghost.BreedId,
                position,
                ghost.PreferredElement,
                ghost.GuildName,
                ghost.PaletteIndex,
                ghost.HeadSkinIndex)
            {
                ProfileType = ghost.ProfileType,
                IsDynamicPopulation = true,
            };

            if (ghost.PreviousMapId > 0)
                character.BlockPreviousMap(ghost.PreviousMapId, ghost.PreviousMapBlockedUntilUtc);

            character.NextMoveDate = ghost.NextMoveUtc == DateTime.MinValue
                ? DateTime.Now
                : ghost.NextMoveUtc.ToLocalTime();

            return character;
        }

        #region Properties

        public override int Id { get; protected set; }

        public override string Name { get; protected set; }

        public override SexTypeEnum Sex { get; protected set; }

        public ushort Level { get; set; }

        public sbyte BreedId { get; set; }

        /// <summary>
        /// Stable element chosen at creation. It keeps the visual equipment
        /// selection and future combat identity aligned.
        /// </summary>
        public ElementType PreferredElement { get; }

        public int PaletteIndex { get; set; }

        public int HeadSkinIndex { get; set; }

        public string GuildName { get; }

        public PopulationProfileType ProfileType { get; set; }

        public ushort FightRequestToken { get; }

        public bool IsSpecialized { get; set; }

        public bool IsMapChangePending { get; set; }

        public bool IsDynamicPopulation { get; set; }

        public int PreviousMapId { get; private set; }

        public DateTime PreviousMapBlockedUntilUtc { get; private set; }

        public bool IsChallengePending { get; set; }

        public bool IsInTemporaryFight { get; set; }

        public bool HasRecentlyGathered(string targetKey)
        {
            return !string.IsNullOrEmpty(targetKey) && m_recentGatherTargets.Contains(targetKey);
        }

        public void RememberGatherTarget(string targetKey)
        {
            if (string.IsNullOrWhiteSpace(targetKey))
                return;

            if (m_recentGatherTargets.Contains(targetKey))
                return;

            m_recentGatherTargets.Enqueue(targetKey);

            while (m_recentGatherTargets.Count > 4)
                m_recentGatherTargets.Dequeue();
        }

        public IPopulationActivity CurrentActivity
        {
            get => m_currentActivity;
            set
            {
                m_currentActivity?.Stop(this);
                m_currentActivity = value;
                m_currentActivity?.Start(this);
            }
        }

        #endregion

        #region Scheduling

        public DateTime NextMoveDate { get; set; }

        public DateTime LastMoveDate { get; private set; }

        public void BlockPreviousMap(int mapId, DateTime blockedUntilUtc)
        {
            PreviousMapId = mapId;
            PreviousMapBlockedUntilUtc = blockedUntilUtc;
        }

        #endregion

        #region Visual Helpers

        public bool PerformVisualMove(Path path)
        {
            if (path == null || path.IsEmpty() || Map == null)
                return false;

            if (!StartMove(path))
                return false;

            m_moveCompletionTimer?.Stop();

            var moveDurationMs = EstimateMoveDuration(path);
            var map = Map;

            m_moveCompletionTimer = map.Area.CallDelayed(moveDurationMs, () =>
            {
                m_moveCompletionTimer = null;

                if (Map != map || !IsMoving())
                    return;

                StopMove();
                LastMoveDate = DateTime.Now;
            });

            return true;
        }

        public bool BeginMapTransition(Path path, Map destinationMap, short destinationCellId, DirectionsEnum destinationDirection, int transferDelayMs = 120)
        {
            if (destinationMap == null)
                return false;

            if (!PerformVisualMove(path))
                return false;

            m_mapTransitionTimer?.Stop();

            var sourceMap = Map;
            var moveDurationMs = EstimateMoveDuration(path);
            var totalDelayMs = moveDurationMs + Math.Max(0, transferDelayMs);

            m_mapTransitionTimer = sourceMap.Area.CallDelayed(totalDelayMs, () =>
            {
                m_mapTransitionTimer = null;
                PopulationManager.Instance.CompleteMapChange(this, sourceMap, destinationMap, destinationCellId, destinationDirection);
            });

            return true;
        }

        public static int EstimateMoveDuration(Path path)
        {
            if (path == null)
                return 0;

            return Math.Max(400, path.MPCost * 300);
        }

        public ulong GetInteractiveEntityId()
        {
            return (ulong)Id;
        }

        public void CancelPendingVisualActions()
        {
            PopulationManager.Instance.ReleaseMapChangeReservation(this);

            if (m_moveCompletionTimer != null)
            {
                m_moveCompletionTimer.Stop();
                m_moveCompletionTimer = null;
            }

            if (m_mapTransitionTimer != null)
            {
                m_mapTransitionTimer.Stop();
                m_mapTransitionTimer = null;
            }

            if (IsMoving())
                StopMove();
        }

        #endregion

        #region Protocol — Appear as a real player

        public override HumanInformations GetHumanInformations()
        {
            var human = base.GetHumanInformations();
            var guild = string.IsNullOrWhiteSpace(GuildName) ? null : GuildManager.Instance.TryGetGuild(GuildName);

            if (guild != null)
                human.Options = new HumanOption[] { new HumanOptionGuild(guild.GetGuildInformations()) };

            return human;
        }

        public override GameContextActorInformations GetGameContextActorInformations(Character character)
        {
            return new GameRolePlayCharacterInformations(
                Id,
                Look.GetEntityLook(),
                GetEntityDispositionInformations(),
                Name,
                GetHumanInformations(),
                0, // no real account
                new ActorAlignmentInformations(0, 0, 0, 0));
        }

        public override bool CanBeSee(WorldObject byObj) => true;

        #endregion

        #region Lifecycle

        public void SetPositionForMapTransfer(ObjectPosition position)
        {
            Position = position;
        }

        protected override void OnDisposed()
        {
            if (m_moveCompletionTimer != null)
            {
                m_moveCompletionTimer.Stop();
                m_moveCompletionTimer = null;
            }

            if (m_mapTransitionTimer != null)
            {
                m_mapTransitionTimer.Stop();
                m_mapTransitionTimer = null;
            }

            m_currentActivity?.Stop(this);
            m_currentActivity = null;

            if (Map != null && Map.IsActor(this))
            {
                Map.Area.ExecuteInContext(() => Position.Map.Leave(this));
            }

            base.OnDisposed();
        }

        #endregion
    }
}

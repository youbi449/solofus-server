using System;
using System.Linq;
using Stump.Core.Timers;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Interactives.Skills;

namespace Stump.Server.WorldServer.Game.Population.Activities
{
    public class GatherActivity : IPopulationActivity
    {
        private SkillHarvest m_target;
        private string m_targetKey;
        private TimedTimerEntry m_completionTimer;
        private bool m_isHarvesting;
        private bool m_isApproachingTarget;

        public string Name => "Gather";

        public bool IsComplete => false;

        public void Start(PopulationCharacter character)
        {
            character.IsSpecialized = true;
        }

        public void Tick(PopulationCharacter character)
        {
            if (m_isHarvesting || m_isApproachingTarget || character.Map == null)
                return;

            if (m_target == null)
            {
                m_target = PopulationManager.Instance.TryReserveGatherTarget(character);
                m_targetKey = m_target != null ? PopulationManager.GetGatherTargetKey(m_target) : null;

                if (m_target == null)
                {
                    PopulationManager.Instance.ScheduleGatherRetry(character);
                    return;
                }
            }

            var interactive = m_target.InteractiveObject;
            if (interactive == null || m_target.Harvested || interactive.State != InteractiveStateEnum.STATE_NORMAL)
            {
                PopulationManager.Instance.ReleaseGatherTarget(character, m_target);
                m_target = null;
                m_targetKey = null;
                PopulationManager.Instance.ScheduleGatherRetry(character);
                return;
            }

            if (!IsAdjacentToInteractive(character, interactive))
            {
                BeginApproach(character, interactive);
                return;
            }

            BeginHarvest(character);
        }

        private void BeginApproach(PopulationCharacter character, InteractiveObject interactive)
        {
            var path = BuildPathToInteractive(character, interactive);
            if (path == null || path.IsEmpty())
            {
                PopulationManager.Instance.ReleaseGatherTarget(character, m_target);
                m_target = null;
                m_targetKey = null;
                PopulationManager.Instance.ScheduleGatherRetry(character);
                return;
            }

            m_isApproachingTarget = true;
            character.NextMoveDate = DateTime.MaxValue;
            character.PerformVisualMove(path);

            int travelDurationMs = EstimateTravelDuration(path);
            m_completionTimer = interactive.Area.CallDelayed(travelDurationMs, () =>
            {
                m_completionTimer = null;
                m_isApproachingTarget = false;
                BeginHarvest(character);
            });
        }

        private void BeginHarvest(PopulationCharacter character)
        {
            var interactive = m_target?.InteractiveObject;
            if (interactive == null || m_target == null || m_target.Harvested || interactive.State != InteractiveStateEnum.STATE_NORMAL)
            {
                PopulationManager.Instance.ReleaseGatherTarget(character, m_target);
                m_target = null;
                m_targetKey = null;
                m_isHarvesting = false;
                PopulationManager.Instance.ScheduleGatherRetry(character);
                return;
            }

            m_isHarvesting = true;
            character.NextMoveDate = DateTime.MaxValue;

            var usedMessage = new InteractiveUsedMessage(
                character.GetInteractiveEntityId(),
                (uint)interactive.ElementId,
                (ushort)m_target.SkillTemplate.Id,
                (ushort)(SkillHarvest.HarvestTime / 100),
                true);

            interactive.Map.ForEach(entry => entry.Client.Send(usedMessage));

            interactive.SetInteractiveState(InteractiveStateEnum.STATE_ANIMATED);
            m_completionTimer = interactive.Area.CallDelayed(SkillHarvest.HarvestTime, () => CompleteHarvest(character));
        }

        public void Stop(PopulationCharacter character)
        {
            character.IsSpecialized = false;

            if (m_completionTimer != null)
            {
                m_completionTimer.Stop();
                m_completionTimer = null;
            }

            if (m_target != null)
            {
                if (m_isHarvesting && !m_target.Harvested && m_target.InteractiveObject != null)
                    m_target.InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_NORMAL);

                PopulationManager.Instance.ReleaseGatherTarget(character, m_target);
                m_target = null;
                m_targetKey = null;
            }

            m_isHarvesting = false;
            m_isApproachingTarget = false;
        }

        private void CompleteHarvest(PopulationCharacter character)
        {
            m_completionTimer = null;

            if (m_target == null)
            {
                m_isHarvesting = false;
                m_isApproachingTarget = false;
                ScheduleNextGatherDecision(character);
                return;
            }

            if (!m_target.Harvested && m_target.InteractiveObject != null)
            {
                character.RememberGatherTarget(m_targetKey);
                m_target.SetHarvested();
                m_target.InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_ACTIVATED);

                var endedMessage = new InteractiveUseEndedMessage((uint)m_target.InteractiveObject.ElementId, (ushort)m_target.SkillTemplate.Id);
                m_target.InteractiveObject.Map.ForEach(entry => entry.Client.Send(endedMessage));
            }

            PopulationManager.Instance.ReleaseGatherTarget(character, m_target);
            m_target = null;
            m_targetKey = null;
            m_isHarvesting = false;
            m_isApproachingTarget = false;
            ScheduleNextGatherDecision(character);
        }

        private static void ScheduleNextGatherDecision(PopulationCharacter character)
        {
            if (PopulationManager.Instance.HasAvailableGatherTarget(character))
                character.NextMoveDate = DateTime.Now.AddMilliseconds(800);
            else
                PopulationManager.Instance.ScheduleGatherRetry(character);
        }

        private static bool IsAdjacentToInteractive(PopulationCharacter character, InteractiveObject interactive)
        {
            return character.Position.Point.GetAdjacentCells(true)
                .Any(x => x.IsInMap() && x.CellId == interactive.Cell.Id);
        }

        private static Path BuildPathToInteractive(PopulationCharacter character, InteractiveObject interactive)
        {
            var map = character.Map;
            if (map == null)
                return null;

            var pathfinder = new Pathfinder(map.CellsInfoProvider);

            var candidate = interactive.Position.Point.GetAdjacentCells(true)
                .Where(x => x.IsInMap())
                .Select(x => map.Cells[x.CellId])
                .Where(x => x != null && x.Walkable && !x.NonWalkableDuringRP)
                .Select(cell => new
                {
                    Cell = cell,
                    Path = pathfinder.FindPath(character.Cell.Id, cell.Id, false)
                })
                .Where(x => x.Path != null && !x.Path.IsEmpty())
                .OrderBy(x => x.Path.MPCost)
                .FirstOrDefault();

            return candidate?.Path;
        }

        private static int EstimateTravelDuration(Path path)
        {
            if (path == null)
                return 0;

            return Math.Max(400, path.MPCost * 300);
        }
    }
}

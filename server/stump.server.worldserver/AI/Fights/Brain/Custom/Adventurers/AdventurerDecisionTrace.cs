using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public enum AdventurerDecisionMarker
    {
        EndTurnMove,
        MovementExecuted,
        EliotropePortalSafetyClosed,
        EliotropePlanningBudgetExhausted,
        EliotropeDirectFallbackAllowed,
        EliotropeRuntimePortalCastRefused,
        ActionSucceeded,
        DamageSucceeded
    }

    public sealed class AdventurerSpellRejectionEvidence
    {
        public AdventurerSpellRejectionEvidence(
            int plannerPass,
            int spellId,
            int candidateCount,
            IEnumerable<string> reasons)
        {
            PlannerPass = plannerPass;
            SpellId = spellId;
            CandidateCount = candidateCount;
            Reasons = new ReadOnlyCollection<string>(
                (reasons ?? Enumerable.Empty<string>()).ToList());
        }

        public int PlannerPass { get; }
        public int SpellId { get; }
        public int CandidateCount { get; }
        public ReadOnlyCollection<string> Reasons { get; }
    }

    public sealed class AdventurerMovementPolicyEvidence
    {
        public AdventurerMovementPolicyEvidence(
            double actorId,
            string policyName,
            string operation)
        {
            ActorId = actorId;
            PolicyName = policyName;
            Operation = operation;
        }

        public double ActorId { get; }
        public string PolicyName { get; }
        public string Operation { get; }
    }

    public sealed class AdventurerDecisionTrace
    {
        private readonly List<string> m_entries = new List<string>();
        private readonly List<AdventurerSpellRejectionEvidence> m_spellRejections =
            new List<AdventurerSpellRejectionEvidence>();
        private readonly HashSet<AdventurerDecisionMarker> m_markers =
            new HashSet<AdventurerDecisionMarker>();
        private readonly List<AdventurerMovementPolicyEvidence> m_movementPolicyEvents =
            new List<AdventurerMovementPolicyEvidence>();
        private bool m_movementAwaitingAction;
        private int m_plannerPass;

        public AdventurerDecisionTrace(string breedName, AdventurerElement element)
        {
            BreedName = string.IsNullOrWhiteSpace(breedName) ? "Generic" : breedName;
            Element = element;
        }

        public string BreedName { get; }

        public AdventurerElement Element { get; }

        public ReadOnlyCollection<string> Entries => m_entries.AsReadOnly();

        public ReadOnlyCollection<AdventurerSpellRejectionEvidence> SpellRejections =>
            m_spellRejections.AsReadOnly();

        public ReadOnlyCollection<AdventurerMovementPolicyEvidence> MovementPolicyEvents =>
            m_movementPolicyEvents.AsReadOnly();

        public bool HasEntries => m_entries.Count > 0;

        public bool HasMovementAwaitingAction => m_movementAwaitingAction;

        public bool HasMarker(AdventurerDecisionMarker marker)
        {
            return m_markers.Contains(marker);
        }

        public void Mark(AdventurerDecisionMarker marker)
        {
            m_markers.Add(marker);
        }

        public void Info(string phase, string reason)
        {
            Add($"{Prefix(phase)} {reason}");
        }

        public void CastSucceeded(int spellId, string spellName, string target, string reason)
        {
            m_movementAwaitingAction = false;
            Mark(AdventurerDecisionMarker.ActionSucceeded);
            Add($"{Prefix(Element.ToString())}: cast {DescribeSpell(spellId, spellName)} on {target} reason={reason}");
        }

        public void RecordMovementExecuted()
        {
            m_movementAwaitingAction = true;
            Mark(AdventurerDecisionMarker.MovementExecuted);
        }

        public void RecordSharedMovementPolicyUse(
            double actorId,
            string policyName,
            string operation)
        {
            m_movementPolicyEvents.Add(new AdventurerMovementPolicyEvidence(
                actorId,
                policyName,
                operation));
        }

        public void PreparePositionOnlyReplan()
        {
            // Keep the cross-turn movement history, but let this turn retry
            // its plan from the new cell.
            m_movementAwaitingAction = false;
            // A stale planned move may already have marked the turn as an
            // end-position move. Clear that local marker so the fresh plan can
            // request a different portal entry from the new cell.
            m_markers.Remove(AdventurerDecisionMarker.EndTurnMove);
        }

        public void CastFailed(int spellId, string spellName, string reason)
        {
            Add($"{Prefix(Element.ToString())}: failed {DescribeSpell(spellId, spellName)} reason={reason}");
        }

        public void RecordSpellRejections(IEnumerable<AdventurerCandidate> candidates)
        {
            m_plannerPass++;
            foreach (var group in (candidates ?? Enumerable.Empty<AdventurerCandidate>())
                .Where(candidate => candidate != null && candidate.SpellId > 0)
                .GroupBy(candidate => candidate.SpellId)
                .Where(group => group.Any() && group.All(candidate => candidate.IsRejected)))
            {
                var reasons = group
                    .Select(candidate => candidate.RejectionReason)
                    .Where(reason => !string.IsNullOrWhiteSpace(reason))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(reason => reason, StringComparer.Ordinal)
                    .ToArray();
                if (reasons.Length == 0)
                    continue;

                m_spellRejections.Add(new AdventurerSpellRejectionEvidence(
                    m_plannerPass,
                    group.Key,
                    group.Count(),
                    reasons));
            }
        }

        public void Move(short cellId, string reason, bool safe)
        {
            Mark(AdventurerDecisionMarker.EndTurnMove);
            Add($"{Prefix("EndTurn")}: moved cell={cellId} reason={reason} safe={safe.ToString().ToLowerInvariant()}");
        }

        public void MoveFailed(short cellId, string reason)
        {
            Add($"{Prefix("Move")}: failed cell={cellId} reason={reason}");
        }

        public void Add(string entry)
        {
            if (!string.IsNullOrWhiteSpace(entry))
                m_entries.Add(entry);
        }

        public override string ToString()
        {
            return string.Join(System.Environment.NewLine, m_entries.ToArray());
        }

        private string Prefix(string phase)
        {
            return $"[AdventurerAI] {BreedName} {phase}";
        }

        private static string DescribeSpell(int spellId, string spellName)
        {
            return string.IsNullOrWhiteSpace(spellName) ? $"spell#{spellId}" : spellName;
        }

        public bool Contains(string text)
        {
            return m_entries.Any(entry => entry.Contains(text));
        }
    }
}

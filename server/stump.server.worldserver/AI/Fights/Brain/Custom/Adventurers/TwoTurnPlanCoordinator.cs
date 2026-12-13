using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Generic two-turn macro-plan memory, shared by every breed. A class
    /// module registers a "setup" cast this turn (a boost, a trap, a summon)
    /// together with the payoff it projected, and the coordinator keeps that
    /// intent alive across the replans of this turn and into the next turn:
    /// the follow-up becomes a scoring bonus while the plan is still live, so
    /// the fighter completes its cycle instead of re-deciding from scratch.
    /// This is the shared version of the per-class evaluators (Iop burst,
    /// Ecaflip Trèfle, Steamer Evolution, Sram invisibility cycle): those
    /// evaluators keep their exact arithmetic, the coordinator adds the
    /// cross-turn memory and the shared "is my setup still worth it" check.
    /// </summary>
    public sealed class TwoTurnPlanCoordinator
    {
        public const string FightStateKey = "adventurer-two-turn-plan";

        /// <summary>Default max rounds a remembered plan stays influential.</summary>
        public const int DefaultMaxPlanAgeRounds = 2;

        public sealed class TwoTurnIntent
        {
            public int SetupSpellId { get; set; }
            public double TargetId { get; set; }
            public int StartedRound { get; set; }
            public double ProjectedPayoff { get; set; }
            public double ProjectedSetupValue { get; set; }
            public string Reason { get; set; }

            /// <summary>
            /// Per-intention lifetime in rounds. Long-investment mechanics
            /// (the Eliotrope portal network: pose → alignment → routed shot)
            /// register a longer window than the default so their payoff turn
            /// stays inside the plan.
            /// </summary>
            public int MaxAgeRounds { get; set; } = DefaultMaxPlanAgeRounds;
        }

        private TwoTurnIntent m_activeIntent;
        private int m_lastSeenRound;

        /// <summary>
        /// Remember that the current turn opened a two-turn plan. Called by a
        /// module (or by the planner gate) right after a setup candidate wins
        /// the ranking with a proven payoff. The optional lifetime overrides
        /// the default two-round window for long-investment mechanics.
        /// </summary>
        public void RememberSetup(
            int round,
            int setupSpellId,
            double targetId,
            double projectedPayoff,
            double projectedSetupValue,
            string reason,
            int maxAgeRounds = DefaultMaxPlanAgeRounds)
        {
            if (setupSpellId <= 0 || projectedPayoff <= 0d)
                return;

            m_lastSeenRound = round;
            m_activeIntent = new TwoTurnIntent
            {
                SetupSpellId = setupSpellId,
                TargetId = targetId,
                StartedRound = round,
                ProjectedPayoff = projectedPayoff,
                ProjectedSetupValue = projectedSetupValue,
                Reason = reason,
                MaxAgeRounds = Math.Max(1, maxAgeRounds)
            };
        }

        /// <summary>
        /// The live plan, or null when it expired (age), when the target died
        /// or changed, or when the setup spell went back on cooldown meaning
        /// the payoff window already passed.
        /// </summary>
        public TwoTurnIntent GetActiveIntent(int currentRound)
        {
            if (m_activeIntent == null)
                return null;

            if (currentRound - m_activeIntent.StartedRound > m_activeIntent.MaxAgeRounds)
            {
                m_activeIntent = null;
                return null;
            }

            return m_activeIntent;
        }

        /// <summary>
        /// Follow-up bonus for a candidate cast this turn: the remembered
        /// payoff is credited (decaying) when the candidate matches the plan
        /// (same target family or a direct damage cast while a setup plan is
        /// active). Never forces a cast: this is a scoring bias only.
        /// </summary>
        public double EvaluateFollowUpBonus(
            int currentRound,
            int spellId,
            double targetId,
            bool isDamage)
        {
            var intent = GetActiveIntent(currentRound);
            if (intent == null)
                return 0d;

            // The setup spell itself must not farm its own bonus twice.
            if (spellId == intent.SetupSpellId)
                return 0d;

            var age = Math.Max(0, currentRound - intent.StartedRound);
            var decay = age == 0 ? 1d : age == 1 ? 0.8d : 0.5d;
            var capped = Math.Min(45d, intent.ProjectedPayoff * 0.35d) * decay;

            // A damage cast on the planned target completes the plan: full
            // bonus. Any other damage cast still benefits from the setup
            // being on the board at a reduced rate.
            if (isDamage)
            {
                if (targetId == intent.TargetId)
                    return capped;

                return capped * 0.5d;
            }

            // A second setup is only mildly supported: stacking setups delays
            // the payoff window and is how bots waste turns.
            return capped * 0.2d;
        }

        /// <summary>
        /// Called when the plan's payoff actually fired (a damage cast landed
        /// on the planned target) so the cycle does not keep paying bonuses.
        /// </summary>
        public void CompletePlan(int spellId, double targetId)
        {
            if (m_activeIntent == null)
                return;

            if (spellId == m_activeIntent.SetupSpellId)
                return;

            if (targetId == m_activeIntent.TargetId)
                m_activeIntent = null;
        }

        public void NotifyRound(int round)
        {
            m_lastSeenRound = round;
            if (m_activeIntent != null
                && round - m_activeIntent.StartedRound > m_activeIntent.MaxAgeRounds)
                m_activeIntent = null;
        }
    }
}

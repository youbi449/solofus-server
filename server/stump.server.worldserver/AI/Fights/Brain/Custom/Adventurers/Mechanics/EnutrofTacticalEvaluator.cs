using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class EnutrofTacticalSnapshot
    {
        public ushort Level { get; set; }

        public AdventurerElement DominantElement { get; set; }

        public int[] LearnedSpellIds { get; set; } = new int[0];
    }

    public sealed class EnutrofTacticalProposal
    {
        public int SpellId { get; set; }

        public bool IsDominantElementDamage { get; set; }

        public bool IsLethal { get; set; }
    }

    public sealed class EnutrofTacticalEvaluation
    {
        public bool Accepted { get; set; }

        public bool HasDominantDamageRoute { get; set; }

        public bool RequiresElementReroute { get; set; }

        public bool IsElementFallback { get; set; }

        public bool AllowOffElementFallback { get; set; }

        public string Reason { get; set; }
    }

    /// <summary>
    /// Pure Enutrof element-route rules. Runtime objects are converted to the
    /// small snapshot and proposal above by the equipment selector and policy.
    /// </summary>
    public static class EnutrofTacticalEvaluator
    {
        public const ushort AirRouteUnlockLevel = 115;

        public const int MonnaieSonnanteState = 5495;
        public const int EboulementState = 5493;
        public const int OrpaillageState = 5494;

        public const double StateSetupComboBonus = 45d;
        public const double WithdrawalComboBonus = 55d;

        private static readonly int[] AirDamageSpellIds = { 13353, 13366, 13365, 13372, 14278, 13367 };
        private static readonly int[] PaWithdrawalSpellIds = { 13365 };
        private static readonly int[] RangeWithdrawalSpellIds = { 13330, 13335 };
        private static readonly int[] MpWithdrawalSpellIds = { 13343, 13345 };

        public static int[] GetAirDamageSpellIds()
        {
            return (int[])AirDamageSpellIds.Clone();
        }

        public static int GetWithdrawalStateId(int spellId)
        {
            switch (spellId)
            {
                case 13365:
                    return MonnaieSonnanteState;
                case 13330:
                case 13335:
                    return EboulementState;
                case 13343:
                case 13345:
                    return OrpaillageState;
                default:
                    return 0;
            }
        }

        public static int GetStateSpellBeforeWithdrawal(int spellId)
        {
            switch (spellId)
            {
                case 13365:
                    return 13353;
                case 13330:
                case 13335:
                    return 13352;
                case 13343:
                case 13345:
                    return 13363;
                default:
                    return 0;
            }
        }

        public static int GetStateIdForStateSpell(int spellId)
        {
            switch (spellId)
            {
                case 13353:
                    return MonnaieSonnanteState;
                case 13352:
                    return EboulementState;
                case 13363:
                    return OrpaillageState;
                default:
                    return 0;
            }
        }

        public static int GetWithdrawalSpellForStateSpell(int spellId)
        {
            switch (spellId)
            {
                case 13353:
                    return 13365;
                case 13352:
                    return 13330;
                case 13363:
                    return 13343;
                default:
                    return 0;
            }
        }

        public static double EvaluateWithdrawalStateCombo(
            int spellId,
            IEnumerable<int> learnedSpellIds,
            IEnumerable<int> targetStateIds)
        {
            var learned = new HashSet<int>(learnedSpellIds ?? new int[0]);
            var targetStates = new HashSet<int>(targetStateIds ?? new int[0]);

            switch (spellId)
            {
                case 13353:
                    return !targetStates.Contains(MonnaieSonnanteState)
                        && PaWithdrawalSpellIds.Any(learned.Contains)
                        ? StateSetupComboBonus
                        : 0d;
                case 13352:
                    return !targetStates.Contains(EboulementState)
                        && RangeWithdrawalSpellIds.Any(learned.Contains)
                        ? StateSetupComboBonus
                        : 0d;
                case 13363:
                    return !targetStates.Contains(OrpaillageState)
                        && MpWithdrawalSpellIds.Any(learned.Contains)
                        ? StateSetupComboBonus
                        : 0d;
                case 13365:
                    return targetStates.Contains(MonnaieSonnanteState)
                        ? WithdrawalComboBonus
                        : 0d;
                case 13330:
                case 13335:
                    return targetStates.Contains(EboulementState)
                        ? WithdrawalComboBonus
                        : 0d;
                case 13343:
                case 13345:
                    return targetStates.Contains(OrpaillageState)
                        ? WithdrawalComboBonus
                        : 0d;
                default:
                    return 0d;
            }
        }

        public static bool IsElementAvailable(AdventurerElement element, ushort level)
        {
            return element != AdventurerElement.Air || level >= AirRouteUnlockLevel;
        }

        public static EnutrofTacticalEvaluation Evaluate(
            EnutrofTacticalSnapshot snapshot,
            EnutrofTacticalProposal proposal)
        {
            if (snapshot == null || proposal == null)
                return Reject(false, "enutrof tactical input missing");

            if (snapshot.DominantElement != AdventurerElement.Air)
            {
                return Accept(
                    hasDominantDamageRoute: true,
                    reason: "enutrof non-air route unchanged");
            }

            var learnedSpellIds = new HashSet<int>(
                snapshot.LearnedSpellIds ?? new int[0]);
            var hasAirDamageRoute = IsElementAvailable(
                    snapshot.DominantElement,
                    snapshot.Level)
                && AirDamageSpellIds.Any(learnedSpellIds.Contains);
            if (!hasAirDamageRoute)
            {
                return new EnutrofTacticalEvaluation
                {
                    Accepted = true,
                    HasDominantDamageRoute = false,
                    RequiresElementReroute = true,
                    IsElementFallback = true,
                    AllowOffElementFallback = true,
                    Reason = "enutrof air route unavailable; marked elemental fallback"
                };
            }

            if (proposal.IsDominantElementDamage
                && learnedSpellIds.Contains(proposal.SpellId))
            {
                return Accept(
                    hasDominantDamageRoute: true,
                    reason: "enutrof learned air damage accepted");
            }

            if (proposal.IsLethal)
            {
                return new EnutrofTacticalEvaluation
                {
                    Accepted = true,
                    HasDominantDamageRoute = true,
                    IsElementFallback = true,
                    AllowOffElementFallback = true,
                    Reason = "enutrof lethal off-element fallback accepted"
                };
            }

            return Reject(
                hasDominantDamageRoute: true,
                reason: "enutrof non-lethal off-element damage rejected");
        }

        private static EnutrofTacticalEvaluation Accept(
            bool hasDominantDamageRoute,
            string reason)
        {
            return new EnutrofTacticalEvaluation
            {
                Accepted = true,
                HasDominantDamageRoute = hasDominantDamageRoute,
                Reason = reason
            };
        }

        private static EnutrofTacticalEvaluation Reject(
            bool hasDominantDamageRoute,
            string reason)
        {
            return new EnutrofTacticalEvaluation
            {
                Accepted = false,
                HasDominantDamageRoute = hasDominantDamageRoute,
                Reason = reason
            };
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SadidaElementSnapshot
    {
        public ushort Level { get; set; }

        public AdventurerElement RequestedElement { get; set; }

        public SpellSemantic[] LearnedSpells { get; set; } = new SpellSemantic[0];
    }

    public sealed class SadidaElementRoute
    {
        public bool Available { get; set; }

        public int[] DominantDamageSpellIds { get; set; } = new int[0];

        public bool FallbackRequired { get; set; }

        public string Reason { get; set; }
    }

    public sealed class SadidaDamageDecision
    {
        public bool Accepted { get; set; }

        public string Reason { get; set; }
    }

    public enum SadidaCandidateExposure
    {
        NormalTargets,
        OneRejectedProbe
    }

    public sealed class SadidaCandidateExposureSnapshot
    {
        public int SpellId { get; set; }

        public AdventurerElement DominantElement { get; set; }

        public int LivingEnemyCount { get; set; }

        public bool HasNormalTarget { get; set; }

        public bool HasOwnedTree { get; set; }

        public bool HasMeaningfulHealNeed { get; set; }
    }

    public sealed class SadidaCandidateExposureDecision
    {
        public SadidaCandidateExposure CandidateExposure { get; set; }

        public string Reason { get; set; }
    }

    public enum SadidaAirMechanicKind
    {
        None,
        Secousse,
        InoculationDirectDamage,
        InoculationOnLeafyTree,
        InoculationOnInfectedEnemy,
        LeafyTreeSetup
    }

    public sealed class SadidaAirMechanicSnapshot
    {
        public int SpellId { get; set; }

        public bool IsAirRoute { get; set; }

        public bool CastFromCurrentCell { get; set; }

        public int ReadyLeafyTreeCount { get; set; }

        public bool TargetIsReadyLeafyTree { get; set; }

        public bool TargetIsInfectedEnemy { get; set; }

        public bool TargetIsEnemy { get; set; }

        public int TriggeredEnemyHitCount { get; set; }

        public int TriggeredDamagePerHit { get; set; }

        public int ProjectedTriggeredDamage { get; set; }

        public bool SpellKnown { get; set; }

        public bool SpellCastable { get; set; }

        public bool HasFreeLeafyTreeCell { get; set; }

        public int AvailableAp { get; set; }

        public int SetupApCost { get; set; }

        public int FollowUpApCost { get; set; }

        public double ProjectedFollowUpValue { get; set; }

        public double BestSimpleTurnValue { get; set; }
    }

    public sealed class SadidaAirMechanicDecision
    {
        public bool Accepted { get; set; }

        public SadidaAirMechanicKind Kind { get; set; }

        public int ProjectedDamage { get; set; }

        public string Reason { get; set; }
    }

    public sealed class SadidaTremblementSnapshot
    {
        public bool IsFireRoute { get; set; }

        public int TreeCount { get; set; }

        public int TriggeredEnemyHitCount { get; set; }

        public int TriggeredDamagePerHit { get; set; }

        public int ProjectedTriggeredDamage { get; set; }
    }

    public sealed class SadidaTremblementDecision
    {
        public bool Accepted { get; set; }

        public int EnemyHitCount { get; set; }

        public int ProjectedDamage { get; set; }

        public string Reason { get; set; }
    }

    public static class SadidaAirMechanicCandidateAdapter
    {
        public static bool TryApply(
            AdventurerCandidate candidate,
            SadidaAirMechanicDecision decision)
        {
            if (candidate == null || decision?.Accepted != true)
                return false;

            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffReason = decision.Reason;
            candidate.ContractOutcome = new AdventurerContractOutcome(
                true,
                decision.Reason);

            if (decision.Kind == SadidaAirMechanicKind.LeafyTreeSetup)
            {
                candidate.IsSetup = true;
                candidate.FollowUpScore = Math.Max(
                    candidate.FollowUpScore,
                    candidate.ExpectedPayoff);
                return true;
            }

            candidate.IsDamage = true;
            candidate.EstimatedDamage = Math.Max(
                0,
                decision.ProjectedDamage);
            return candidate.EstimatedDamage > 0;
        }

        public static bool HasRealDamageProof(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Sadida
                && ctx.DominantElement == AdventurerElement.Air
                && candidate != null
                && (candidate.SpellId == 13559 || candidate.SpellId == 13569)
                && candidate.MechanicPayoffEvaluated
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0
                && candidate.ContractOutcome?.HasMeaningfulOutcome == true;
        }

        public static bool HasLeafyTreeSetupProof(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Sadida
                && ctx.DominantElement == AdventurerElement.Air
                && candidate != null
                && candidate.SpellId == 13560
                && candidate.IsSetup
                && candidate.MechanicPayoffEvaluated
                && candidate.ExpectedPayoff > 0d
                && candidate.PlannedSetupSpellId == 13560
                && (candidate.PlannedFollowUpSpellId == 13559
                    || candidate.PlannedFollowUpSpellId == 13569)
                && candidate.PlannedSetupApCost > 0
                && candidate.PlannedFollowUpApCost > 0
                && candidate.ContractOutcome?.HasMeaningfulOutcome == true;
        }
    }

    public static class SadidaTremblementCandidateAdapter
    {
        public const int TremblementSpellId = 13514;

        public static bool TryApply(
            AdventurerCandidate candidate,
            SadidaTremblementDecision decision)
        {
            if (candidate == null || decision?.Accepted != true)
                return false;

            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffReason = decision.Reason;
            candidate.IsDamage = true;
            candidate.EstimatedDamage = Math.Max(0, decision.ProjectedDamage);
            candidate.AreaDamageEnemyCount = Math.Max(1, decision.EnemyHitCount);
            candidate.ContractOutcome = new AdventurerContractOutcome(
                true,
                decision.Reason);
            return candidate.EstimatedDamage > 0;
        }

        public static bool HasRealDamageProof(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Sadida
                && ctx.DominantElement == AdventurerElement.Fire
                && candidate != null
                && candidate.SpellId == TremblementSpellId
                && candidate.MechanicPayoffEvaluated
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0
                && candidate.ContractOutcome?.HasMeaningfulOutcome == true;
        }
    }

    /// <summary>
    /// Pure Sadida element-route rules.
    /// </summary>
    public static class SadidaTacticalEvaluator
    {
        public const ushort AirRouteUnlockLevel = 145;

        public const int TremblementTriggerRadius = 3;

        public static bool IsElementAvailable(
            AdventurerElement element,
            ushort level)
        {
            return element != AdventurerElement.Air
                || level >= AirRouteUnlockLevel;
        }

        public static SadidaElementRoute EvaluateRoute(
            SadidaElementSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return new SadidaElementRoute
                {
                    FallbackRequired = true,
                    Reason = "sadida element snapshot missing"
                };
            }

            var dominantSpellIds = (snapshot.LearnedSpells ?? new SpellSemantic[0])
                .Where(semantic => semantic != null
                    && semantic.SpellId > 0
                    && semantic.Damages.Any(damage => damage != null
                        && damage.AverageValue > 0
                        && MatchesElement(snapshot.RequestedElement, damage.Element)))
                .Select(semantic => semantic.SpellId)
                .Distinct()
                .ToArray();
            var available = IsElementAvailable(
                    snapshot.RequestedElement,
                    snapshot.Level)
                && dominantSpellIds.Length > 0;

            return new SadidaElementRoute
            {
                Available = available,
                DominantDamageSpellIds = dominantSpellIds,
                FallbackRequired = !available,
                Reason = available
                    ? "sadida learned elemental damage route available"
                    : "sadida learned elemental damage route unavailable; fallback required"
            };
        }

        public static int[] OrderDominantDamageSpells(
            SadidaElementRoute route,
            IEnumerable<int> preferredSpellIds)
        {
            if (route == null || !route.Available)
                return new int[0];

            var available = new HashSet<int>(
                route.DominantDamageSpellIds ?? new int[0]);
            var seen = new HashSet<int>();

            return (preferredSpellIds ?? new int[0])
                .Concat(route.DominantDamageSpellIds ?? new int[0])
                .Where(spellId => available.Contains(spellId) && seen.Add(spellId))
                .ToArray();
        }

        public static SadidaDamageDecision EvaluateDamageCandidate(
            SadidaElementRoute route,
            AdventurerElement dominantElement,
            SpellSemantic candidate,
            bool isLethal,
            bool dominantDamageAvailableThisTurn = true)
        {
            var hasDamage = candidate != null
                && candidate.Damages.Any(damage => damage != null
                    && damage.AverageValue > 0);
            var matchesDominantElement = candidate != null
                && candidate.Damages.Any(damage => damage != null
                    && damage.AverageValue > 0
                    && MatchesElement(dominantElement, damage.Element));

            if (hasDamage
                && !matchesDominantElement
                && !isLethal)
            {
                if (route?.Available == true && dominantDamageAvailableThisTurn)
                {
                    return new SadidaDamageDecision
                    {
                        Accepted = false,
                        Reason = "sadida learned " + dominantElement
                            + " route rejects non-lethal off-element damage"
                    };
                }

                return new SadidaDamageDecision
                {
                    Accepted = true,
                    Reason = "sadida off-element filler because dominant damage is unavailable this turn"
                };
            }

            return new SadidaDamageDecision
            {
                Accepted = true,
                Reason = isLethal
                    ? "sadida lethal damage accepted"
                    : "sadida elemental damage accepted"
            };
        }

        public static SadidaAirMechanicDecision EvaluateAirMechanic(
            SadidaAirMechanicSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.IsAirRoute)
                return RejectAirMechanic("sadida Air mechanic route is unavailable");

            if (snapshot.SpellId == 13559)
            {
                var projectedDamage = ResolveTriggeredDamage(snapshot);
                if (snapshot.ReadyLeafyTreeCount <= 0
                    || snapshot.TriggeredEnemyHitCount <= 0
                    || projectedDamage <= 0)
                {
                    return RejectAirMechanic(
                        "secousse needs a ready leafy tree and an enemy in its triggered zone");
                }

                if (!snapshot.CastFromCurrentCell)
                {
                    return RejectAirMechanic(
                        "secousse is tree-centered; moving the caster has no payoff");
                }

                return new SadidaAirMechanicDecision
                {
                    Accepted = true,
                    Kind = SadidaAirMechanicKind.Secousse,
                    ProjectedDamage = projectedDamage,
                    Reason = "secousse has real leafy-tree triggered damage"
                };
            }

            if (snapshot.SpellId == 13569)
            {
                var projectedDamage = ResolveTriggeredDamage(snapshot);
                if (!snapshot.TargetIsReadyLeafyTree
                    && !snapshot.TargetIsInfectedEnemy)
                {
                    if (!snapshot.TargetIsEnemy || projectedDamage <= 0)
                    {
                        return RejectAirMechanic(
                            "inoculation needs a living enemy or a ready leafy tree");
                    }

                    return new SadidaAirMechanicDecision
                    {
                        Accepted = true,
                        Kind = SadidaAirMechanicKind.InoculationDirectDamage,
                        ProjectedDamage = projectedDamage,
                        Reason = "inoculation has direct Air damage on an ordinary enemy"
                    };
                }

                if (snapshot.TriggeredEnemyHitCount <= 0
                    || projectedDamage <= 0)
                {
                    return RejectAirMechanic(
                        "inoculation needs an enemy in its triggered zone");
                }

                return new SadidaAirMechanicDecision
                {
                    Accepted = true,
                    Kind = snapshot.TargetIsReadyLeafyTree
                        ? SadidaAirMechanicKind.InoculationOnLeafyTree
                        : SadidaAirMechanicKind.InoculationOnInfectedEnemy,
                    ProjectedDamage = projectedDamage,
                    Reason = snapshot.TargetIsReadyLeafyTree
                        ? "inoculation consumes a ready leafy tree for real Air damage"
                        : "inoculation repeats from an enemy with state 263"
                };
            }

            if (snapshot.SpellId == 13560)
            {
                if (!snapshot.SpellKnown
                    || !snapshot.SpellCastable
                    || !snapshot.HasFreeLeafyTreeCell
                    || snapshot.TriggeredEnemyHitCount <= 0)
                {
                    return RejectAirMechanic(
                        "leafy tree has no concrete legal Air follow-up");
                }

                if (snapshot.AvailableAp
                    < snapshot.SetupApCost + snapshot.FollowUpApCost)
                {
                    return RejectAirMechanic(
                        "leafy tree cannot keep enough AP for its Air follow-up");
                }

                if (snapshot.ProjectedFollowUpValue
                    <= snapshot.BestSimpleTurnValue)
                {
                    return RejectAirMechanic(
                        "leafy tree Air follow-up does not beat the best simple turn");
                }

                return new SadidaAirMechanicDecision
                {
                    Accepted = true,
                    Kind = SadidaAirMechanicKind.LeafyTreeSetup,
                    Reason = "leafy tree unlocks a stronger concrete Air follow-up"
                };
            }

            return RejectAirMechanic("sadida Air mechanic spell is unsupported");
        }

        public static bool IsInTremblementPulse(int manhattanDistance)
        {
            return manhattanDistance >= 0
                && manhattanDistance <= TremblementTriggerRadius;
        }

        public static int CountEnemiesInTremblementPulse(
            IEnumerable<int> manhattanDistancesToTree)
        {
            return (manhattanDistancesToTree ?? Enumerable.Empty<int>())
                .Count(IsInTremblementPulse);
        }

        public static bool ShouldDeferFolleForFireTremblement(
            AdventurerElement dominantElement,
            bool hasOwnedTree,
            int existingTremblementHits)
        {
            if (dominantElement != AdventurerElement.Fire)
                return false;

            if (!hasOwnedTree)
                return true;

            return existingTremblementHits > 0;
        }

        public static bool ShouldOfferFireTree(
            int spellId,
            bool knowsBasicTree,
            bool canSummon,
            int newlyCoveredEnemies)
        {
            if (!canSummon || newlyCoveredEnemies <= 0)
                return false;

            return spellId == 13519 || (spellId == 13560 && !knowsBasicTree);
        }

        public static SadidaTremblementDecision EvaluateTremblement(
            SadidaTremblementSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.IsFireRoute)
                return RejectTremblement("sadida Fire tremblement route is unavailable");

            if (snapshot.TreeCount <= 0)
            {
                return RejectTremblement(
                    "tremblement needs a big tree on the board");
            }

            var projectedDamage = snapshot.ProjectedTriggeredDamage > 0
                ? snapshot.ProjectedTriggeredDamage
                : snapshot.TriggeredEnemyHitCount * snapshot.TriggeredDamagePerHit;
            if (snapshot.TriggeredEnemyHitCount <= 0 || projectedDamage <= 0)
            {
                return RejectTremblement(
                    "tremblement needs an enemy in a tree C3");
            }

            return new SadidaTremblementDecision
            {
                Accepted = true,
                EnemyHitCount = snapshot.TriggeredEnemyHitCount,
                ProjectedDamage = projectedDamage,
                Reason = "tremblement pulses every big tree C3"
            };
        }

        public static SadidaCandidateExposureDecision EvaluateCandidateExposure(
            SadidaCandidateExposureSnapshot snapshot)
        {
            if (snapshot == null || snapshot.HasNormalTarget)
                return NormalExposure("sadida normal tactical targets available");

            if ((snapshot.SpellId == 13519
                    || snapshot.SpellId == 13530
                    || snapshot.SpellId == 13534
                    || snapshot.SpellId == 13560)
                && snapshot.DominantElement != AdventurerElement.Fire)
            {
                return RejectedProbe("sadida tree setup belongs to fire profile");
            }

            if (snapshot.SpellId == 13530 && !snapshot.HasOwnedTree)
                return RejectedProbe("puissance sylvestre needs an owned tree");

            if (snapshot.SpellId == 13564 && snapshot.LivingEnemyCount < 2)
                return RejectedProbe("folle requires at least two living enemies");

            if (snapshot.SpellId == 13569)
            {
                return RejectedProbe(
                    "inoculation needs a living enemy or a ready leafy tree");
            }

            if (snapshot.SpellId == 13525)
                return RejectedProbe("soothing bramble needs a wounded non-self ally");

            if (snapshot.SpellId == 13532
                && (!snapshot.HasOwnedTree || !snapshot.HasMeaningfulHealNeed))
            {
                return RejectedProbe("natural gift needs owned tree and missing ally hp");
            }

            return NormalExposure("sadida tactical target is not gated");
        }

        private static SadidaCandidateExposureDecision NormalExposure(
            string reason)
        {
            return new SadidaCandidateExposureDecision
            {
                CandidateExposure = SadidaCandidateExposure.NormalTargets,
                Reason = reason
            };
        }

        private static SadidaCandidateExposureDecision RejectedProbe(
            string reason)
        {
            return new SadidaCandidateExposureDecision
            {
                CandidateExposure = SadidaCandidateExposure.OneRejectedProbe,
                Reason = reason
            };
        }

        private static SadidaAirMechanicDecision RejectAirMechanic(
            string reason)
        {
            return new SadidaAirMechanicDecision
            {
                Kind = SadidaAirMechanicKind.None,
                Reason = reason
            };
        }

        private static SadidaTremblementDecision RejectTremblement(
            string reason)
        {
            return new SadidaTremblementDecision
            {
                Reason = reason
            };
        }

        private static int ResolveTriggeredDamage(
            SadidaAirMechanicSnapshot snapshot)
        {
            return snapshot.ProjectedTriggeredDamage > 0
                ? snapshot.ProjectedTriggeredDamage
                : snapshot.TriggeredEnemyHitCount
                    * snapshot.TriggeredDamagePerHit;
        }

        private static bool MatchesElement(
            AdventurerElement expected,
            ElementType actual)
        {
            switch (expected)
            {
                case AdventurerElement.Fire:
                    return actual == ElementType.Fire;
                case AdventurerElement.Water:
                    return actual == ElementType.Water;
                case AdventurerElement.Earth:
                    return actual == ElementType.Earth;
                case AdventurerElement.Air:
                    return actual == ElementType.Air;
                case AdventurerElement.Neutral:
                    return actual == ElementType.Neutral;
                default:
                    return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class OsamodasCandidateDecision
    {
        public OsamodasCandidateDecision(
            bool shouldCreateCandidate,
            bool isAllowed,
            string rejectionReason,
            double policyScore = 0d)
        {
            ShouldCreateCandidate = shouldCreateCandidate;
            IsAllowed = isAllowed;
            RejectionReason = rejectionReason;
            PolicyScore = policyScore;
        }

        public bool ShouldCreateCandidate { get; }

        public bool IsAllowed { get; }

        public string RejectionReason { get; }

        public double PolicyScore { get; }
    }

    public sealed class OsamodasAdventurerPolicy : AdventurerBreedPolicy
    {
        public const int CompanionDominantSummonActionPointBonus = 2;

        private const int MotivatingShot = 12554;
        private const int Whip = 12557;
        private const int Recall = 12564;
        private const int Ponction = 14026;
        private const int EquilibreBestial = 14025;
        private const int AnimalBlessing = 14028;
        private const int InformoMonsterId = 5813;
        private static readonly int[] SummonSpells = { 13998, 14006, 14007, 14008, 14009, 14010 };
        private static readonly int[] ChargeSpells = { 14026, 14025, 14028 };

        /// <summary>
        /// Highest rank the native invocation resolves. 13997 declares creature
        /// effects for states 1213/1214/1215 (Tofu), 1217/1218/1219, 1221/1222/1223
        /// and 1225/1226/1227, so ranks 1 to 3 summon a creature. The fourth rank
        /// state (1216/1220/1224/1228) is the morphose transition: the next whip
        /// casts 14155, which clears the rank and applies Depleted (1212), so the
        /// next invocation resolves to the Informo placeholder 5813 instead.
        /// </summary>
        public const int TopUsableChargeRank = 3;

        // 14155 (Le Fouet d'Osamodas) is the only spell in the charge chain
        // whose effect list applies Depleted (1212). Planning it as a charge
        // setup ends the machine and the next invocation resolves to the
        // Informo placeholder 5813.
        private static readonly int[] DepletedApplyingSpells = { 14155 };

        private static readonly int[] TofuMonsterIds = { 5789, 5790, 5791 };
        private static readonly int[] CrapaudMonsterIds = { 5792, 5793, 5794 };
        private static readonly int[] BouftouMonsterIds = { 5795, 5796, 5797 };
        private static readonly int[] DragonMonsterIds = { 5798, 5799, 5800 };

        private static readonly HashSet<int> FireSynergySpells = new HashSet<int> { 12548, 12551, 12557 };
        private static readonly HashSet<int> AirSynergySpells = new HashSet<int> { 12549, 12560, 12600, 12557 };
        private static readonly HashSet<int> EarthSynergySpells = new HashSet<int> { 12555, 12563, 12604, 12614, 12557 };
        private static readonly HashSet<int> WaterSynergySpells = new HashSet<int> { 12601, 12605, 12615, 12557 };
        private static readonly HashSet<int> DirectDamageSpells = new HashSet<int>
        {
            12548, 12549, 12551, 12555, 12557, 12560, 12563, 12600, 12601, 12604, 12605, 12614, 12615
        };

        // Every Osamodas damage line carries the hidden whip (24658 -> 13992)
        // that adds one family charge, whichever family the spell belongs to.
        // Feeding those casts to a caster that already holds the top rank
        // destroys the ready charge instead of improving the next summon.
        private static readonly HashSet<int> ChargeGrantingDamageSpells = new HashSet<int>(
            Enum.GetValues(typeof(OsamodasSummonFamily))
                .Cast<OsamodasSummonFamily>()
                .SelectMany(OsamodasSummonChargeRules.GetChargeGrantingDamageSpells));

        public OsamodasAdventurerPolicy()
            : base(PlayableBreedEnum.Osamodas, "Osamodas summon support policy", 4, 6, false, 8d, 16d, 5d)
        {
        }

        public static bool IsDominantFamilySummon(AdventurerElement dominantElement, int monsterId)
        {
            switch (GetPreferredFamily(dominantElement))
            {
                case OsaSummonFamily.Tofu:
                    return TofuMonsterIds.Contains(monsterId);
                case OsaSummonFamily.Bouftou:
                    return BouftouMonsterIds.Contains(monsterId);
                case OsaSummonFamily.Crapaud:
                    return CrapaudMonsterIds.Contains(monsterId);
                case OsaSummonFamily.Dragon:
                    return DragonMonsterIds.Contains(monsterId);
                default:
                    return false;
            }
        }

        public override bool UsesCellTargeting(int spellId, SpellSemantic semantic)
        {
            // Some low-level Osamodas summon semantics are not flagged as summon.
            // Their spell id is the authoritative source for the planner.
            return IsOsamodasSummonSpell(spellId);
        }

        public static bool IsOsamodasSummonSpell(int spellId)
        {
            return SummonSpells.Contains(spellId);
        }

        public static OsamodasCandidateDecision DecideSummonCandidate(
            AdventurerElement dominantElement,
            IEnumerable<int> learnedSpellIds,
            int spellId)
        {
            if (!IsOsamodasSummonSpell(spellId))
                return new OsamodasCandidateDecision(false, false, "not an osamodas summon");

            var learned = new HashSet<int>(learnedSpellIds ?? Enumerable.Empty<int>());
            var allowed = learned.Contains(spellId);
            return new OsamodasCandidateDecision(
                true,
                allowed,
                allowed ? null : "osamodas summon is not learned");
        }

        public static OsamodasCandidateDecision DecideRecallCandidate(
            bool isOwnedSummon,
            double lifeRatio,
            int nearestEnemyDistance)
        {
            if (!isOwnedSummon)
            {
                return new OsamodasCandidateDecision(
                    true,
                    false,
                    "osamodas recall requires an owned summon",
                    -100d);
            }

            var obsolete = lifeRatio <= 0.25d
                || nearestEnemyDistance < 0
                || nearestEnemyDistance > 8;
            return new OsamodasCandidateDecision(
                true,
                obsolete,
                obsolete ? null : "osamodas recall target is still useful",
                obsolete ? 105d : -100d);
        }

        /// <summary>
        /// Reaching rank 2 is the first point where another damage cast would
        /// risk the native 14155 overflow. If every summon slot is occupied,
        /// recycle only the least valuable owned summon so the pending charge
        /// can be consumed by a real invocation instead of stalling or making
        /// an Informo placeholder.
        /// </summary>
        public static bool ShouldRecycleFullSummonBoard(
            bool boardFull,
            int preferredFamilyRank,
            bool isOwnedSummon,
            bool isLeastValuableTarget)
        {
            return boardFull
                && preferredFamilyRank >= ChargeGrantingDamageRankCeiling
                && isOwnedSummon
                && isLeastValuableTarget;
        }

        public static IEnumerable<FightActor> SelectRecallTargets(
            FightActor caster,
            IEnumerable<FightActor> ownedSummons)
        {
            var targets = (ownedSummons ?? Enumerable.Empty<FightActor>())
                .Where(summon => summon != null)
                .ToList();
            if (targets.Count > 0)
                return targets;

            return caster != null
                ? new[] { caster }
                : Enumerable.Empty<FightActor>();
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            var family = ResolveSummonFamily(ctx, spellId);
            if (!family.HasValue || ctx?.Fighter?.Fight?.Map == null)
                return null;

            var actions = new AdventurerActions(ctx);
            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic?.Range > 0 ? semantic.Range : 3, 8));
            var legalCells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= maxRange)
                .ToList();
            var decision = DecideSummonCandidate(
                ctx.DominantElement,
                GetKnownSummonSpellIds(ctx),
                spellId);
            if (!decision.IsAllowed)
                return legalCells.OrderBy(cell => cell.Id).Take(1).ToList();

            var usefulCells = legalCells
                .Where(cell => HasSummonPayoff(ctx, family.Value, cell)
                    && !BlocksAllyMoreThanEnemy(ctx, family.Value, cell)
                    && actions.FindCastPlanOnCell(spellId, cell) != null)
                .OrderBy(cell => Math.Abs(DistanceToNearestEnemy(ctx, cell) - PreferredSummonDistance(family.Value)))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToList();
            if (usefulCells.Count > 0)
                return usefulCells;

            // An Osamodas must not pass while it has a legal forward summon.
            // This is deliberately weaker than the ideal-cell scoring above.
            var emergencyCells = legalCells
                .Where(cell => IsEmergencySummonCell(ctx, cell))
                .Where(cell => actions.FindCastPlanOnCell(spellId, cell) != null)
                .OrderBy(cell => BlocksAllyMoreThanEnemy(ctx, family.Value, cell) ? 1 : 0)
                .ThenBy(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToList();
            if (emergencyCells.Count > 0)
                return emergencyCells;

            // Last resort: keep any cell the runtime can actually cast from,
            // otherwise the whole summon spellbook is silently dead because
            // every preference cell was line-of-sight blocked.
            return legalCells
                .Where(cell => actions.FindCastPlanOnCell(spellId, cell) != null)
                .OrderBy(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12)
                .ToList();
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null)
                return null;

            if (spellId == MotivatingShot)
            {
                return OwnedSummons(ctx)
                    .Where(summon => IsUsefulSummon(ctx, summon))
                    .OrderByDescending(summon => ScoreOwnedSummon(ctx, summon))
                    .ThenBy(summon => summon.Id)
                    .ToList();
            }

            if (spellId == Recall)
            {
                return SelectRecallTargets(ctx.Fighter, OwnedSummons(ctx))
                    .OrderBy(summon => ScoreOwnedSummon(ctx, summon))
                    .ThenBy(summon => summon.Id)
                    .ToList();
            }

            if (spellId == Ponction)
            {
                return OwnedSummons(ctx)
                    .Where(summon => IsSummonFamily(summon, GetPreferredFamily(ctx)))
                    .OrderByDescending(summon => ScoreOwnedSummon(ctx, summon))
                    .ThenBy(summon => summon.Id)
                    .ToList();
            }

            if (spellId == EquilibreBestial || spellId == AnimalBlessing)
                return new[] { ctx.Fighter };

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;

            // Rappel is encoded as a control spell in the generic semantic
            // table, but its 2.73 target is an allied summon. Normalize it
            // before the shared utility evaluator asks for an enemy target.
            if (candidate?.SpellId == Recall
                && IsOwnedOsamodasSummonTarget(ctx, candidate.Target))
            {
                candidate.IsControl = false;
                candidate.IsDebuff = false;
                candidate.IsDamage = false;
                candidate.IsBuff = true;
                candidate.IsSetup = false;
                candidate.EstimatedDamage = 0;
            }

            // Le Fouet d'Osamodas (14155) is a self-cast utility whose effect
            // chain applies Tofu rank 4 (1216) and then Depleted (1212). It is
            // not a charge spell: the net result is Depleted, so casting it
            // wipes whatever rank the companion had built and the next
            // invocation resolves to the Informo placeholder 5813. It reached
            // the planner through generic utility generation rather than the
            // charge list, so it is rejected here instead of in
            // CanUseChargeSpell.
            if (candidate != null && AddsDepletedState(candidate.SpellId))
            {
                reason = "osamodas whip would clear the summon charge";
                return true;
            }

            // Charge-granting damage keeps feeding the hidden whip. The planner
            // must re-read the charge state after each such cast; otherwise it can
            // stack several candidates from one snapshot and overflow the family
            // before the invocation gets a chance to consume it.
            if (candidate != null && IsChargeGrantingDamageSpell(candidate.SpellId))
            {
                if (!CanSpendChargeGrantingDamage(ResolvePreferredFamilyRank(ctx)))
                {
                    reason = "osamodas damage would burn the ready summon charge";
                    return true;
                }

                candidate.RequiresImmediateReplan = true;
            }

            if (candidate != null && IsChargeSpell(candidate.SpellId))
            {
                if (!CanUseChargeSpell(ctx, candidate))
                {
                    reason = "osamodas charge would not improve the next summon";
                    return true;
                }

                candidate.IsDamage = false;
                candidate.EstimatedDamage = 0;
                candidate.IsBuff = true;
                candidate.IsControl = false;
                candidate.IsDebuff = false;
                candidate.IsSetup = false;
                candidate.IsSummonChargeSetup = true;
                candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, 120d);
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = 880d;
                candidate.MechanicPayoffReason = "osamodas charge before summon";
                candidate.IntentSource = "OsamodasAdventurerPolicy";
                candidate.IntentPurpose = "charge before invocation";
                return false;
            }

            if (candidate != null
                && candidate.IsDamage
                && DirectDamageSpells.Contains(candidate.SpellId)
                && !MatchesDominantFamily(ctx, candidate.SpellId))
            {
                reason = "osamodas off-element damage rejected";
                return true;
            }

            var family = ResolveSummonFamily(ctx, candidate != null ? candidate.SpellId : 0);
            if (family.HasValue)
            {
                var decision = DecideSummonCandidate(
                    ctx != null ? ctx.DominantElement : AdventurerElement.Unknown,
                    GetKnownSummonSpellIds(ctx),
                    candidate.SpellId);
                if (!decision.IsAllowed)
                {
                    reason = decision.RejectionReason;
                    return true;
                }

                if (!HasSummonPayoff(ctx, family.Value, candidate.CastCell)
                    && !IsEmergencySummonCell(ctx, candidate.CastCell))
                {
                    reason = "osamodas summon has no useful cell";
                    return true;
                }

                if (ShouldDeferInvocationForCharge(
                        HasPreferredFamilyCharge(ctx),
                        HasAnyFamilyCharge(ctx)))
                {
                    reason = "osamodas invocation needs a charge";
                    return true;
                }

                return false;
            }

            if (candidate?.SpellId == MotivatingShot
                && !IsUsefulOwnedSummonTarget(ctx, candidate.Target))
            {
                reason = "osamodas summon support has no useful summon";
                return true;
            }

            if (candidate?.SpellId == MotivatingShot
                && HasSpellBuff(ctx, candidate.Target, MotivatingShot))
            {
                reason = "osamodas motivating shot is already active";
                return true;
            }

            if (candidate?.SpellId == Recall)
            {
                var ownedSummon = IsOwnedOsamodasSummonTarget(ctx, candidate.Target);
                var decision = DecideRecallCandidate(
                    ownedSummon,
                    ownedSummon ? LifeRatio(candidate.Target) : 1d,
                    ownedSummon ? DistanceToNearestEnemy(ctx, candidate.Target.Cell) : -1);
                if (!decision.IsAllowed && !ShouldRecycleSummonForCharge(ctx, candidate.Target))
                {
                    reason = decision.RejectionReason;
                    return true;
                }
            }

            return false;
        }

        public override bool AllowsFallbackDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsDamage
                || !IsChargeGrantingDamageSpell(candidate.SpellId))
            {
                return true;
            }

            // The fallback is built after the normal planner has exhausted its
            // candidates. It must obey the same charge ceiling, otherwise the
            // "avoid empty turn" escape hatch feeds 13992 past rank 3 and the
            // next invocation produces the Informo placeholder.
            return CanSpendChargeGrantingDamage(ResolvePreferredFamilyRank(ctx));
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var family = ResolveSummonFamily(ctx, candidate.SpellId);
            if (family.HasValue)
            {
                var preferred = GetPreferredFamily(ctx);
                var score = family.Value == preferred ? 95d : -100d;
                score += ScoreSummonVariant(candidate.SpellId);

                var nearestEnemyDistance = DistanceToNearestEnemy(ctx, candidate.CastCell);
                if (nearestEnemyDistance >= 0)
                    score += Math.Max(0, 24 - Math.Abs(nearestEnemyDistance - PreferredSummonDistance(family.Value)) * 6);

                if (family.Value == OsaSummonFamily.Bouftou && HasMeleeEnemy(ctx))
                    score += 20d;
                if (family.Value == OsaSummonFamily.Dragon && HasWoundedAlly(ctx))
                    score += 14d;
                if (family.Value == OsaSummonFamily.Crapaud)
                    score += 10d;
                if (family.Value == OsaSummonFamily.Tofu && HasTofuBurstPlan(ctx))
                    score += 12d;

                // Empty summon board: board presence beats Fossile spam.
                if (family.Value == preferred && !HasPreferredFamilySummon(ctx))
                    score += 280d;

                // A pending charge only creates its rank if the invocation is
                // actually planned this turn. Keep the summon ahead of the
                // damage filler so the charge has a real follow-up, and let
                // the execution order run the charge first.
                if (family.Value == preferred
                    && !HasPreferredFamilySummon(ctx)
                    && HasUsableChargeForSummon(ctx, candidate))
                {
                    candidate.MechanicPayoffEvaluated = true;
                    candidate.MechanicPayoffScore = Math.Max(candidate.MechanicPayoffScore, 320d);
                    candidate.MechanicPayoffReason = "osamodas invocation consumes the pending charge";
                    score += 320d;
                }

                // The fourth charge locks the chain on the spent rank: the
                // whip only re-triggers 14155 from there, so the invocation is
                // the single action that clears it (14179 removes every rank
                // state). Without this the Osa just keeps attacking and never
                // summons again for the rest of the fight.
                if (family.Value == preferred
                    && !HasPreferredFamilySummon(ctx)
                    && HasSpentChargeLock(ctx))
                {
                    candidate.MechanicPayoffEvaluated = true;
                    candidate.MechanicPayoffScore = Math.Max(candidate.MechanicPayoffScore, 360d);
                    candidate.MechanicPayoffReason = "osamodas invocation clears the spent charge";
                    score += 360d;
                }

                return score;
            }

            if (candidate.SpellId == Recall)
            {
                var ownedSummon = IsOwnedOsamodasSummonTarget(ctx, candidate.Target);
                if (ShouldRecycleSummonForCharge(ctx, candidate.Target))
                    return 145d + ScoreOwnedSummon(ctx, candidate.Target);

                return DecideRecallCandidate(
                    ownedSummon,
                    ownedSummon ? LifeRatio(candidate.Target) : 1d,
                    ownedSummon ? DistanceToNearestEnemy(ctx, candidate.Target.Cell) : -1)
                    .PolicyScore;
            }

            if (candidate.SpellId == MotivatingShot)
                return IsUsefulOwnedSummonTarget(ctx, candidate.Target) ? 150d + ScoreOwnedSummon(ctx, candidate.Target) : -100d;

            if (DirectDamageSpells.Contains(candidate.SpellId))
                return ScoreDamageSpell(ctx, candidate);

            return 0d;
        }

        private static double ScoreDamageSpell(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var score = 0d;
            if (MatchesDominantFamily(ctx, candidate.SpellId))
                score += 26d;
            if (HasPreferredFamilySummon(ctx))
                score += 18d;
            else
                score -= 140d;

            if (candidate.SpellId == Whip && HasUsefulOwnedSummon(ctx))
                score += 24d;
            if ((candidate.SpellId == 12548 || candidate.SpellId == 12551) && HasWoundedAlly(ctx))
                score += 22d;
            if ((candidate.SpellId == 12555 || candidate.SpellId == 12614) && HasMeleeEnemy(ctx))
                score += 18d;
            if (candidate.SpellId == 12563 && HasGroupedEnemies(ctx))
                score += 35d;
            if (candidate.SpellId == 12560 && CountOwnedFamily(ctx, OsaSummonFamily.Tofu) >= 1)
                score += 28d + CountOwnedFamily(ctx, OsaSummonFamily.Tofu) * 6d;
            if (candidate.SpellId == 12615 && HasPreferredFamilySummon(ctx))
                score += 18d;

            return score;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var family = ResolveSummonFamily(ctx, candidate != null ? candidate.SpellId : 0);
            if (family.HasValue)
            {
                switch (family.Value)
                {
                    case OsaSummonFamily.Tofu:
                        return "summon_tofu";
                    case OsaSummonFamily.Bouftou:
                        return "summon_bouftou";
                    case OsaSummonFamily.Dragon:
                        return "summon_dragonnet";
                    case OsaSummonFamily.Crapaud:
                        return "summon_crapaud";
                }
            }

            if (candidate == null)
                return "direct_damage";

            if (candidate.SpellId == MotivatingShot)
                return "buff_summon";
            if (candidate.SpellId == Recall)
                return "recycle_summon";
            if ((candidate.SpellId == 12548 || candidate.SpellId == 12551 || candidate.SpellId == Whip) && HasWoundedAlly(ctx))
                return "heal_support";

            return "direct_damage";
        }

        private static bool MatchesDominantFamily(AdventurerContext ctx, int spellId)
        {
            if (ctx == null)
                return false;

            switch (ctx.DominantElement)
            {
                case AdventurerElement.Fire:
                    return FireSynergySpells.Contains(spellId);
                case AdventurerElement.Air:
                    return AirSynergySpells.Contains(spellId);
                case AdventurerElement.Earth:
                    return EarthSynergySpells.Contains(spellId);
                case AdventurerElement.Water:
                    return WaterSynergySpells.Contains(spellId);
                default:
                    return false;
            }
        }

        private static bool HasSummonPayoff(AdventurerContext ctx, OsaSummonFamily family, Cell cell)
        {
            if (ctx?.Fighter == null || cell == null)
                return false;

            var distance = DistanceToNearestEnemy(ctx, cell);
            if (distance < 0)
                return false;

            if (distance <= PreferredSummonDistance(family) + 2)
                return true;

            if (family == OsaSummonFamily.Bouftou && distance <= 4 && HasMeleeEnemy(ctx))
                return true;
            if (family == OsaSummonFamily.Bouftou && IsForwardSummonSetup(ctx, cell, distance))
                return true;
            if (family == OsaSummonFamily.Dragon && distance <= 5 && HasWoundedAlly(ctx))
                return true;
            if (family == OsaSummonFamily.Crapaud && distance <= 6)
                return true;
            if (family == OsaSummonFamily.Tofu && distance <= 5)
                return true;

            return false;
        }

        private static bool HasUsefulOwnedSummonFamily(AdventurerContext ctx, OsaSummonFamily family)
        {
            return OwnedSummons(ctx)
                .Any(entry => IsSummonFamily(entry, family) && IsUsefulSummon(ctx, entry));
        }

        private static bool HasPreferredFamilySummon(AdventurerContext ctx)
        {
            return ctx != null && HasUsefulOwnedSummonFamily(ctx, GetPreferredFamily(ctx));
        }

        private static bool HasUsefulOwnedSummon(AdventurerContext ctx)
        {
            return OwnedSummons(ctx).Any(summon => IsUsefulSummon(ctx, summon));
        }

        private static bool IsUsefulOwnedSummonTarget(AdventurerContext ctx, FightActor target)
        {
            return IsOwnedOsamodasSummonTarget(ctx, target)
                && IsUsefulSummon(ctx, target);
        }

        /// <summary>
        /// Selects the single owned summon that may be recalled to make room
        /// for a charge-backed invocation. Ordinary useful summons remain
        /// protected by the normal recall decision.
        /// </summary>
        public static bool ShouldRecycleSummonForCharge(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null
                || target == null
                || !IsOwnedOsamodasSummonTarget(ctx, target))
                return false;

            var ownedSummons = OwnedSummons(ctx)
                .OrderBy(summon => ScoreOwnedSummon(ctx, summon))
                .ThenBy(summon => summon.Id)
                .ToList();
            var leastValuable = ownedSummons.FirstOrDefault();

            return ShouldRecycleFullSummonBoard(
                !ctx.Fighter.CanSummon(),
                ResolvePreferredFamilyRank(ctx),
                true,
                leastValuable != null && leastValuable.Id == target.Id);
        }

        private static bool HasSpellBuff(AdventurerContext ctx, FightActor target, int spellId)
        {
            return ctx != null
                && target != null
                && target.GetBuffs(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.Id == spellId).Any();
        }

        /// <summary>
        /// With the summon board full, leftover AP must end as summon support
        /// current summon support instead of an idle turn. The heal is worth
        /// something only when an owned summon actually misses health.
        /// </summary>
        private static double ScoreCompanionHeal(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate?.Target == null || !IsOwnedOsamodasSummonTarget(ctx, candidate.Target))
                return -100d;

            var missingHp = candidate.Target.MaxLifePoints > 0
                ? Math.Max(0, candidate.Target.MaxLifePoints - candidate.Target.LifePoints)
                : 0;
            if (missingHp <= 0)
                return -40d;

            var support = 34d
                + Math.Min(30d, missingHp * 0.12d)
                + (HasUsefulOwnedSummon(ctx) ? 16d : 0d);
            return support - (GetKnownSummonSpellIds(ctx).Any()
                && !HasPreferredFamilySummon(ctx) ? 80d : 0d);
        }

        private static IEnumerable<FightActor> OwnedSummons(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return Enumerable.Empty<FightActor>();

            var direct = ctx.Fighter.Summons == null
                ? Enumerable.Empty<FightActor>()
                : ctx.Fighter.Summons
                    .Where(entry => entry != null && entry.IsAlive() && IsOwnedOsamodasSummonTarget(ctx, entry))
                    .Cast<FightActor>();

            var allies = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(entry => entry != null && entry.IsAlive() && IsOwnedOsamodasSummonTarget(ctx, entry));

            var fightActors = ctx.Fighter.Fight == null
                ? Enumerable.Empty<FightActor>()
                : ctx.Fighter.Fight.GetAllFighters(entry => entry != null
                    && entry.IsAlive()
                    && IsOwnedOsamodasSummonTarget(ctx, entry));

            return direct.Concat(allies).Concat(fightActors).GroupBy(entry => entry.Id).Select(group => group.First());
        }

        private static bool IsOwnedOsamodasSummonTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null
                || target == null
                || target == ctx.Fighter
                || target.Summoner == null)
            {
                return false;
            }

            return target.Summoner == ctx.Fighter
                || ctx.Fighter.Summoner != null && target.Summoner == ctx.Fighter.Summoner
                || target.Summoner.Summoner != null && target.Summoner.Summoner == ctx.Fighter;
        }

        /// <summary>
        /// The 5813 Informo placeholder is an owned but family-less invocation:
        /// it occupies the summon slot without earning the dominant family
        /// bonus. The 2.73 invocation spell lists 5813 first and the real
        /// family creature after it, so the charge state is what selects the
        /// creature; a charge-less cast always resolves to this placeholder.
        /// Recognition is used to keep the planner from valuing it as a real
        /// summon.
        /// </summary>
        public static bool IsInformoPlaceholder(FightActor summon)
        {
            if (summon == null)
                return false;

            return GetSummonMonsterIds(summon).Contains(InformoMonsterId);
        }

        private static bool IsUsefulSummon(AdventurerContext ctx, FightActor summon)
        {
            return summon != null
                && summon.IsAlive()
                && !IsUselessSummon(ctx, summon)
                && DistanceToNearestEnemy(ctx, summon.Cell) <= 7;
        }

        private static bool IsUselessSummon(AdventurerContext ctx, FightActor summon)
        {
            if (summon == null || !summon.IsAlive())
                return false;

            if (LifeRatio(summon) <= 0.25d)
                return true;

            var distance = DistanceToNearestEnemy(ctx, summon.Cell);
            return distance < 0 || distance > 8;
        }

        private static double ScoreOwnedSummon(AdventurerContext ctx, FightActor summon)
        {
            if (summon == null)
                return -100d;

            var distance = DistanceToNearestEnemy(ctx, summon.Cell);
            var score = distance < 0 ? 0d : Math.Max(0d, 28d - distance * 3d);
            score += LifeRatio(summon) <= 0.45d ? 6d : 18d;

            var monster = summon as SummonedMonster;
            if (monster != null && IsSummonFamily(monster, GetPreferredFamily(ctx)))
                score += 20d;

            return score;
        }

        private static bool IsSummonFamily(FightActor summon, OsaSummonFamily family)
        {
            if (summon == null)
                return false;

            var ids = GetSummonMonsterIds(summon).ToArray();
            return family == OsaSummonFamily.Tofu
                ? ids.Any(id => TofuMonsterIds.Contains(id))
                : family == OsaSummonFamily.Bouftou
                    ? ids.Any(id => BouftouMonsterIds.Contains(id))
                    : family == OsaSummonFamily.Crapaud
                        ? ids.Any(id => CrapaudMonsterIds.Contains(id))
                        : family == OsaSummonFamily.Dragon
                            && ids.Any(id => DragonMonsterIds.Contains(id));
        }

        private static IEnumerable<int> GetSummonMonsterIds(FightActor summon)
        {
            var monster = summon as SummonedMonster;
            if (monster?.Monster != null)
            {
                yield return monster.Monster.MonsterId;
                if (monster.Monster.Template != null)
                    yield return monster.Monster.Template.Id;
            }

            int parsed;
            var mapName = summon.GetMapRunningFighterName();
            if (!string.IsNullOrWhiteSpace(mapName) && int.TryParse(mapName, out parsed))
                yield return parsed;

            var named = summon as AIFighter;
            if (named != null && !string.IsNullOrWhiteSpace(named.Name) && int.TryParse(named.Name, out parsed))
                yield return parsed;
        }

        private static OsaSummonFamily GetPreferredFamily(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return OsaSummonFamily.Dragon;
                case AdventurerElement.Air:
                    return OsaSummonFamily.Tofu;
                case AdventurerElement.Earth:
                    return OsaSummonFamily.Bouftou;
                case AdventurerElement.Water:
                    return OsaSummonFamily.Crapaud;
                default:
                    return OsaSummonFamily.Bouftou;
            }
        }

        private static OsaSummonFamily GetPreferredFamily(AdventurerContext ctx)
        {
            return ResolvePreferredFamily(
                ctx != null ? ctx.DominantElement : AdventurerElement.Unknown,
                family => HasKnownSummon(ctx, family));
        }

        private static OsaSummonFamily ResolvePreferredFamily(
            AdventurerElement dominantElement,
            Func<OsaSummonFamily, bool> hasKnownSummon)
        {
            var dominantFamily = GetPreferredFamily(dominantElement);
            if (hasKnownSummon != null && hasKnownSummon(dominantFamily))
                return dominantFamily;

            var families = new[]
            {
                OsaSummonFamily.Tofu,
                OsaSummonFamily.Bouftou,
                OsaSummonFamily.Dragon,
                OsaSummonFamily.Crapaud
            };

            foreach (var family in families)
            {
                if (hasKnownSummon != null && hasKnownSummon(family))
                    return family;
            }

            return dominantFamily;
        }

        private static IEnumerable<int> GetKnownSummonSpellIds(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return Enumerable.Empty<int>();

            return SummonSpells
                .Where(spellId => ctx.Fighter.GetSpell(spellId) != null)
                .ToArray();
        }

        private static bool HasKnownSummon(AdventurerContext ctx, OsaSummonFamily family)
        {
            return ctx?.Fighter != null
                && SummonSpells.Any(spellId => ctx.Fighter.GetSpell(spellId) != null);
        }

        private static OsaSummonFamily? ResolveSummonFamily(AdventurerContext ctx, int spellId)
        {
            return IsOsamodasSummonSpell(spellId) && ctx != null
                ? GetPreferredFamily(ctx)
                : (OsaSummonFamily?)null;
        }

        private static int PreferredSummonDistance(OsaSummonFamily family)
        {
            switch (family)
            {
                case OsaSummonFamily.Bouftou:
                    return 1;
                case OsaSummonFamily.Tofu:
                    return 2;
                case OsaSummonFamily.Dragon:
                case OsaSummonFamily.Crapaud:
                    return 3;
                default:
                    return 2;
            }
        }

        private static double ScoreSummonVariant(int spellId)
        {
            var index = Array.IndexOf(SummonSpells, spellId);
            return index < 0 ? 0d : Math.Max(0d, 12d - index * 4d);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx == null || cell == null || ctx.Enemies == null)
                return -1;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? -1 : distances.Min();
        }

        private static bool IsForwardSummonSetup(AdventurerContext ctx, Cell cell, int summonDistance)
        {
            if (ctx?.Fighter?.Cell == null || cell == null || summonDistance < 0)
                return false;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            return currentDistance > 0
                && summonDistance < currentDistance
                && summonDistance <= 10;
        }

        private static bool IsEmergencySummonCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Cell == null || cell == null)
                return false;

            var currentDistance = DistanceToNearestEnemy(ctx, ctx.Fighter.Cell);
            var summonDistance = DistanceToNearestEnemy(ctx, cell);
            return currentDistance >= 0
                && summonDistance >= 0
                && summonDistance <= currentDistance;
        }

        private static int CountOwnedFamily(AdventurerContext ctx, OsaSummonFamily family)
        {
            return OwnedSummons(ctx).Count(summon => IsSummonFamily(summon, family));
        }

        private static bool HasTofuBurstPlan(AdventurerContext ctx)
        {
            return ctx?.DominantElement == AdventurerElement.Air && CountOwnedFamily(ctx, OsaSummonFamily.Tofu) == 0;
        }

        private static bool HasMeleeEnemy(AdventurerContext ctx)
        {
            return ctx?.Enemies != null
                && ctx.Fighter != null
                && ctx.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= 3);
        }

        private static bool HasGroupedEnemies(AdventurerContext ctx)
        {
            var enemies = (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList();

            return enemies.Any(first => enemies.Any(second =>
                second != first && first.Position.Point.ManhattanDistanceTo(second.Position.Point) <= 2));
        }

        private static bool HasWoundedAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0
                    && ally != ctx.Fighter
                    && ally.LifePoints / (double)ally.MaxLifePoints <= 0.75d);
        }

        private static bool BlocksAllyMoreThanEnemy(AdventurerContext ctx, OsaSummonFamily family, Cell cell)
        {
            if (ctx?.Allies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            var nearAlly = ctx.Allies.Any(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && ally != ctx.Fighter
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);

            if (!nearAlly)
                return false;

            var enemyDistance = DistanceToNearestEnemy(ctx, cell);
            return family != OsaSummonFamily.Bouftou || enemyDistance > 2;
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }

        public static bool IsChargeSpell(int spellId)
        {
            return ChargeSpells.Contains(spellId);
        }

        public static bool CanUseChargeSpell(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null || !IsChargeSpell(candidate.SpellId))
                return false;

            if (!GetKnownSummonSpellIds(ctx).Any())
                return false;

            var summonApCost = CheapestSummonApCost(ctx);
            if (summonApCost <= 0 || ctx.Fighter.AP < candidate.ApCost + summonApCost)
                return false;

            var preferred = GetPreferredFamily(ctx);
            var chargeFamily = ToChargeFamily(preferred);
            var activeStates = OsamodasSummonChargeRules.AllRankStateIds.Where(ctx.Fighter.HasState).ToList();
            var currentFamily = OsamodasSummonChargeRules.GetCurrentFamily(activeStates);

            if (currentFamily.HasValue && currentFamily.Value != chargeFamily)
            {
                return candidate.SpellId == EquilibreBestial
                    && NextChargeFamily(currentFamily.Value) == chargeFamily;
            }

            var rank = OsamodasSummonChargeRules.GetRank(activeStates, chargeFamily);
            if (candidate.SpellId == Ponction)
            {
                return CanPonctionImproveNextSummon(
                    currentFamily,
                    chargeFamily,
                    rank,
                    IsSummonFamily(candidate.Target, preferred));
            }

            if (candidate.SpellId == EquilibreBestial)
                return ctx.Fighter.HasState(OsamodasSummonChargeRules.DepletedStateId);

            if (rank >= 2)
                return false;

            return candidate.SpellId != AnimalBlessing || rank == 0;
        }

        internal static bool CanPonctionImproveNextSummon(
            OsamodasSummonFamily? currentFamily,
            OsamodasSummonFamily preferredFamily,
            int rank,
            bool targetMatchesPreferredFamily)
        {
            if (!targetMatchesPreferredFamily || rank >= 2)
                return false;

            // Ponction derives the charge family from the owned invocation it
            // targets. After an invocation, 14179 legitimately leaves the
            // caster depleted (1212), so requiring an already-active family
            // made Ponction unreachable exactly when it should restore charge.
            return !currentFamily.HasValue || currentFamily.Value == preferredFamily;
        }

        private static OsamodasSummonFamily NextChargeFamily(OsamodasSummonFamily family)
        {
            return (OsamodasSummonFamily)(((int)family + 1) % 4);
        }

        private static bool HasUsableChargeForSummon(
            AdventurerContext ctx,
            AdventurerCandidate summon)
        {
            if (ctx?.Fighter == null || summon == null)
                return false;

            return TryFindUsableChargeSpellApCost(ctx, ctx.Fighter.AP - summon.ApCost, out _);
        }

        /// <summary>
        /// 2.73 Osamodas: 13997 conditions every creature entry on a rank
        /// state 1 to 3 plus the marker 1232 the invocation applies. With no
        /// rank at all the cast only reaches the Depleted branches, which
        /// summon the Informo placeholder 5813 (40 HP, no attack spell), so
        /// the AP is better spent building a real rank first. Any rank,
        /// including the spent rank 4, keeps the invocation available because
        /// it is also what clears the chain.
        /// </summary>
        public static bool ShouldDeferInvocationForCharge(
            bool hasPreferredFamilyCharge,
            bool hasAnyFamilyCharge)
        {
            return !hasPreferredFamilyCharge && !hasAnyFamilyCharge;
        }

        /// <summary>
        /// Spells whose effect list applies the Depleted state (1212) end the
        /// charge machine instead of advancing it. 14155 (Le Fouet
        /// d'Osamodas) adds Tofu rank 4 (1216) and then Depleted, so a
        /// companion planning it as a charge setup wastes the charge and the
        /// next invocation resolves to the Informo placeholder 5813.
        /// </summary>
        public static bool AddsDepletedState(int spellId)
        {
            return DepletedApplyingSpells.Contains(spellId);
        }

        public static bool IsChargeGrantingDamageSpell(int spellId)
        {
            return ChargeGrantingDamageSpells.Contains(spellId);
        }

        /// <summary>
        /// 13992 casts 14155 as soon as the caster already holds the top usable
        /// rank, replacing the ready creature with the spent rank 4 plus
        /// Depleted. The turn planner scores every candidate against the rank it
        /// can see when the plan starts, so a plan that stacks several family
        /// attacks reaches the overflow even though each candidate looked safe.
        /// Keeping one rank of headroom turns reaching rank 3 into a two-turn
        /// affair and keeps 14155 out of the common rotation.
        /// </summary>
        public const int ChargeGrantingDamageRankCeiling = TopUsableChargeRank - 1;

        public static bool CanSpendChargeGrantingDamage(int rank)
        {
            return rank < ChargeGrantingDamageRankCeiling;
        }

        /// <summary>
        /// The native whip keeps every rank state it added, and the fourth
        /// charge adds rank 4 on top of them together with Depleted. From there
        /// 13992 only re-triggers 14155, so no damage cast can rebuild a real
        /// rank: the invocation is the way out because it casts 14179, which
        /// removes every charge state.
        /// </summary>
        public static bool HasSpentChargeLock(AdventurerContext ctx)
        {
            return ResolvePreferredFamilyRank(ctx) > TopUsableChargeRank;
        }

        /// <summary>
        /// A rank 1-3 charge resolves to a creature. Rank 4 is the spent
        /// morphose state the native chain leaves with Depleted: no creature
        /// is left to invoke, but 13997 still reports a charge, so invoking is
        /// the only way to clear it (14179 removes every rank state).
        /// </summary>
        public static bool HasPreferredFamilyCharge(AdventurerContext ctx)
        {
            return ResolvePreferredFamilyRank(ctx) > 0;
        }

        public static bool HasAnyFamilyCharge(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && OsamodasSummonChargeRules.AllRankStateIds.Any(ctx.Fighter.HasState);
        }

        private static int ResolvePreferredFamilyRank(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return 0;

            var activeStates = OsamodasSummonChargeRules.AllRankStateIds.Where(ctx.Fighter.HasState).ToList();
            return OsamodasSummonChargeRules.GetRank(activeStates, ToChargeFamily(GetPreferredFamily(ctx)));
        }

        private static bool TryFindUsableChargeSpellApCost(
            AdventurerContext ctx,
            int availableAp,
            out int apCost)
        {
            apCost = 0;
            if (ctx?.Fighter == null)
                return false;

            foreach (var chargeId in ChargeSpells)
            {
                var spell = ctx.Fighter.GetSpell(chargeId);
                if (spell?.CurrentSpellLevel == null)
                    continue;

                var cost = (int)spell.CurrentSpellLevel.ApCost;
                if (cost <= 0 || cost > availableAp)
                    continue;

                var probe = new AdventurerCandidate
                {
                    SpellId = chargeId,
                    ApCost = cost,
                    Semantic = spell.Semantic ?? SpellSemanticCache.Get(spell)
                };
                if (!CanUseChargeSpell(ctx, probe))
                    continue;

                apCost = cost;
                return true;
            }

            return false;
        }

        private static int CheapestSummonApCost(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return 0;

            var costs = SummonSpells
                .Select(spellId => ctx.Fighter.GetSpell(spellId))
                .Where(spell => spell != null && spell.CurrentSpellLevel != null)
                .Select(spell => (int)spell.CurrentSpellLevel.ApCost)
                .Where(cost => cost > 0)
                .ToArray();

            return costs.Length == 0 ? 0 : costs.Min();
        }

        private static OsamodasSummonFamily ToChargeFamily(OsaSummonFamily family)
        {
            switch (family)
            {
                case OsaSummonFamily.Tofu:
                    return OsamodasSummonFamily.Tofu;
                case OsaSummonFamily.Crapaud:
                    return OsamodasSummonFamily.Crapaud;
                case OsaSummonFamily.Dragon:
                    return OsamodasSummonFamily.Dragonnet;
                default:
                    return OsamodasSummonFamily.Bouftou;
            }
        }

        private enum OsaSummonFamily
        {
            Bouftou,
            Tofu,
            Dragon,
            Crapaud
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class XelorAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int TelefragState = 244;
        private const int TelefragAlternateState = 251;
        private const int CadranSpellId = 13258;
        private const int CadranMonsterId = 3960;
        private const int CompliceMonsterId = 5144;
        private const int TemporalShieldSpellId = 13297;
        // Raulebaque (13262) is the base profile of the Instabilité
        // Temporelle pair; 13301 is the alternate variant, never learned by a
        // companion, so the branch below was unreachable.
        private const int TemporalInstabilitySpellId = 13262;
        private const int TemporalShieldStateId = 3998;
        private const int TemporalShieldThreatDistance = 2;

        // These spells can profit from a Telefrag. That is a broader set than
        // the spells that actually remove the Telefrag state.
        private static readonly HashSet<int> TelefragPayoffs = new HashSet<int>
        {
            13244,   // Aiguille
            13248,   // Demotivation
            13253,   // Rayon Obscur
            13254,   // Fletrissement
            13256,   // Horloge
            13257,   // Poussiere Temporelle
            13290, // Petrification
            13298  // Clepsydre
        };

        // Keep this list tied to the live 2.73 effect semantics. Aiguille is
        // deliberately absent: it arms a delayed trigger and does not consume
        // the Telefrag state on the root cast.
        private static readonly HashSet<int> TelefragConsumers = new HashSet<int>
        {
            13248,   // Demotivation
            13259,   // Vol du Temps
            13261    // Sablier de Xelor
        };

        private static readonly HashSet<int> TelefragSetups = new HashSet<int>
        {
            13245,   // Gelure
            13249,   // Teleportation
            13252,   // Frappe de Xelor
            13287, // Complice
            13281, // Souvenir
            13294, // Pendule
            13299, // Engrenage
            CadranSpellId,
            13260,   // Momification
            13296  // Desynchronisation
        };

        private static readonly HashSet<int> UnsafeAutomaticSetupSpells = new HashSet<int>
        {
            13250,   // Paradoxe Temporel
            13289  // Distorsion Temporelle
        };

        private static readonly HashSet<int> PaControlSpells = new HashSet<int>
        {
            13242,   // Ralentissement
            13244,   // Aiguille
            13246,   // Flou
            13256,   // Horloge
            13290  // Petrification
        };

        public XelorAdventurerPolicy()
            : base(PlayableBreedEnum.Xelor, "Xelor angle/telefrag policy", 3, 5, false, 12d, 14d, 4d)
        {
        }

        public override bool UsesCellTargeting(int spellId, SpellSemantic semantic)
        {
            return spellId == 13287 || spellId == CadranSpellId;
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if ((spellId != 13287 && spellId != CadranSpellId) || ctx?.Fighter?.Fight?.Map == null)
                return null;

            if (spellId == 13287 && HasOwnedComplice(ctx))
                return Enumerable.Empty<Cell>();

            if (spellId == CadranSpellId && HasOwnedCadran(ctx))
                return Enumerable.Empty<Cell>();

            var origin = ctx.Fighter.Position.Point;
            var spell = ctx.Fighter.GetSpell(spellId);
            var minRange = spell?.CurrentSpellLevel != null
                ? Math.Max(0, spell.CurrentSpellLevel.MinRange)
                : 1;
            var maxRange = spell?.CurrentSpellLevel != null
                ? Math.Max(minRange, spell.CurrentSpellLevel.Range)
                : 5;
            var maxEnemyDistance = spellId == CadranSpellId ? int.MaxValue : 5;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !HasOwnedSummonOnCell(ctx, cell)
                    && !BlocksAlly(ctx, cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) >= minRange
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= maxRange
                    && DistanceToNearestEnemy(ctx, cell) >= 2
                    && DistanceToNearestEnemy(ctx, cell) <= maxEnemyDistance)
                .OrderBy(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(10)
                .ToList();
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Enemies == null || semantic == null)
                return null;

            // Contre (13255) reflects damage on the caster: the semantic carries
            // no offensive/heal/buff capability, so without this explicit
            // self target the common planner never generates a candidate.
            if (spellId == 13255 && ctx.Fighter != null)
                return new[] { ctx.Fighter };

            // Bouclier Temporel (13297) is the Contre variant: it protects an
            // ally that will really take contact damage next turn.
            if (spellId == TemporalShieldSpellId && ctx.Fighter != null)
            {
                var targets = new List<FightActor> { ctx.Fighter };
                targets.AddRange((ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && ally.Id != ctx.Fighter.Id));
                return targets
                    .Where(actor => actor != null
                        && actor.IsAlive()
                        && !actor.HasState(TemporalShieldStateId))
                    .OrderByDescending(actor => ScoreTemporalShieldTarget(ctx, actor))
                    .ThenBy(actor => actor.Id)
                    .ToList();
            }

            if (!semantic.IsOffensive
                && !semantic.IsControl
                && !semantic.IsDebuff
                && !semantic.IsMovement
                && !TelefragPayoffs.Contains(spellId)
                && !TelefragSetups.Contains(spellId)
                && spellId != 13246)
            {
                return null;
            }

            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderByDescending(enemy => ScoreXelorTarget(ctx, enemy, spellId, semantic))
                .ThenBy(enemy => enemy.Id)
                .ToList();
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            if (candidate.SpellId == TemporalInstabilitySpellId)
            {
                var evaluation = XelorTelefragTacticalRules.EvaluateTemporalInstability(
                    ctx,
                    candidate.CastCell,
                    candidate.Spell);
                if (!evaluation.Accepted)
                {
                    reason = evaluation.Reason;
                    return true;
                }

                candidate.IsSetup = true;
                candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, evaluation.Score);
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = Math.Max(candidate.MechanicPayoffScore, evaluation.Score);
                candidate.MechanicPayoffReason = evaluation.Reason;
                candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
                candidate.ExpectedPayoff = Math.Max(candidate.ExpectedPayoff, evaluation.Score);
            }

            if (IsSelfDefenseSpell(candidate)
                && !ShouldUseSelfDefense(ctx, candidate))
            {
                reason = "xelor self-defense has no threat or missing health payoff";
                return true;
            }

            if (candidate.SpellId == TemporalShieldSpellId)
            {
                if (!IsTemporalShieldWorthCasting(ctx, candidate))
                {
                    reason = "temporal shield has no proven contact threat";
                    return true;
                }

                // 13297 nests a conditional heal (sub-spell 13322), but its
                // real payoff is the delayed teleport shield; keep it out of
                // the heal lane so a full-HP protected ally stays castable.
                candidate.IsHeal = false;
                candidate.EstimatedHeal = 0;
                candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, 60d);
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = Math.Max(candidate.MechanicPayoffScore, 40d);
                candidate.MechanicPayoffReason = "temporal shield protects a contact-threatened ally";
            }

            // Contre (13255) is a CastAnotherSpell setup: without a declared
            // follow-up value the common planner rejects it as a pointless
            // setup before the defensive score can compete.
            if (candidate.SpellId == 13255)
                candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, 60d);

            if (XelorTelefragTacticalRules.IsAutomaticSpellForbidden(candidate.SpellId))
            {
                reason = "synchro gameplay disabled";
                return true;
            }

            if (UnsafeAutomaticSetupSpells.Contains(candidate.SpellId))
            {
                reason = "unsafe xelor time displacement automation disabled";
                return true;
            }

            if (candidate.SpellId == 13246 && !FlouHurtsEnemiesMore(ctx))
            {
                reason = "flou has no team AP payoff";
                return true;
            }

            if (candidate.SpellId == 13260 && !ShouldUseMomification(ctx, candidate))
            {
                reason = "momification has no telefrag payoff";
                return true;
            }

            if ((candidate.SpellId == 13296 || candidate.SpellId == 13247)
                && !HasTelefragEnemy(ctx)
                && !HasImmediateTelefragPayoff(ctx, candidate.ApCost))
            {
                reason = "xelor setup has no immediate telefrag payoff";
                return true;
            }

            if (candidate.SpellId == CadranSpellId && !ShouldUseCadran(ctx, candidate))
            {
                reason = "cadran has no immediate payoff";
                return true;
            }

            if (candidate.SpellId == 13287 && HasOwnedComplice(ctx))
            {
                if (!candidate.MechanicPayoffEvaluated
                    || candidate.PlannedSetupSpellId <= 0
                    || candidate.PlannedFollowUpSpellId <= 0)
                {
                    reason = "complice already active";
                    return true;
                }
            }

            if (IsTelefragConsumer(candidate)
                && candidate.Target != null
                && !IsTelefragged(candidate.Target)
                && candidate.SpellId != XelorTelefragTacticalRules.FletrissementSpellId
                && HasReachableTelefragTarget(ctx, candidate.SpellId)
                && !IsLethal(candidate))
            {
                reason = "better telefrag target exists";
                return true;
            }

            return false;
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Xelor
                && candidate?.Target != null
                && candidate.Target.IsAlive();
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var score = 0d;
            if (TelefragPayoffs.Contains(candidate.SpellId))
            {
                if (IsTelefragged(candidate.Target))
                {
                    if (candidate.SpellId == XelorTelefragTacticalRules.FletrissementSpellId)
                        score += 120d;
                    else
                        score += candidate.SpellId == 13253 ? 70d : 45d;
                    if (IsTelefragConsumer(candidate))
                        candidate.RequiresImmediateReplan = true;
                }
                else
                    score -= 18d;
            }

            if (PaControlSpells.Contains(candidate.SpellId))
            {
                score += 12d;
                if (candidate.TargetAP >= 8)
                    score += 22d;
                if (IsTelefragged(candidate.Target))
                    score += 18d;
            }

            if (TelefragSetups.Contains(candidate.SpellId))
            {
                score += HasTelefragEnemy(ctx) ? 4d : 24d;
                if (HasImmediateTelefragPayoff(ctx, candidate.ApCost))
                    score += 24d;
            }

            if (candidate.SpellId == 13257)
                score += CountTelefragEnemies(ctx) >= 2 ? 36d : 8d;

            if (candidate.SpellId == CadranSpellId)
                score += ShouldUseCadran(ctx, candidate) ? 18d : -80d;

            if (candidate.SpellId == 13287 && !HasOwnedComplice(ctx))
                score += 16d;

            if (candidate.SpellId == TemporalShieldSpellId)
            {
                score += IsTemporalShieldWorthCasting(ctx, candidate) ? 140d : -90d;
                return score;
            }

            if (IsSelfDefenseSpell(candidate))
            {
                if (candidate.SpellId == 13255)
                {
                    if (candidate.Target != null && candidate.Target != ctx.Fighter)
                        return 0d;
                    score += ShouldUseSelfDefense(ctx, candidate) ? 140d : -90d;
                    return score;
                }

                score += ShouldUseSelfDefense(ctx, candidate) ? 96d : -60d;
            }

            if (IsLethal(candidate))
                score += 80d;

            return score;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (IsLethal(candidate))
                return "burst_damage";
            if (candidate.IsHeal || IsProtection(candidate.Semantic) || candidate.SpellId == 13255)
                return "survival";
            if (TelefragSetups.Contains(candidate.SpellId))
                return "create_telefrag";
            if (IsTelefragConsumer(candidate) && IsTelefragged(candidate.Target))
                return "consume_telefrag";
            if (TelefragPayoffs.Contains(candidate.SpellId) && IsTelefragged(candidate.Target))
                return "telefrag_payoff";
            if (PaControlSpells.Contains(candidate.SpellId) || candidate.IsControl || candidate.IsDebuff)
                return "pa_control";
            if (candidate.IsMovement)
                return "positioning";
            if (candidate.IsDamage)
                return HasTelefragEnemy(ctx) ? "burst_damage" : "fallback_damage";

            return "fallback_damage";
        }

        private static double ScoreXelorTarget(AdventurerContext ctx, FightActor target, int spellId, SpellSemantic semantic)
        {
            if (target == null)
                return 0d;

            var score = 0d;
            if (IsTelefragged(target))
                score += TelefragPayoffs.Contains(spellId) ? 90d : 30d;
            if (target.LifePoints > 0 && semantic.TotalAverageDamage >= target.LifePoints)
                score += 80d;
            if (target.AP >= 8)
                score += PaControlSpells.Contains(spellId) ? 45d : 12d;
            if (target.LifePoints > 0 && target.MaxLifePoints > 0)
                score += Math.Max(0d, 1d - target.LifePoints / (double)target.MaxLifePoints) * 25d;
            if (ctx?.Fighter?.Position != null && target.Position != null)
                score -= ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point) * 0.25d;

            return score;
        }

        private static bool ShouldUseMomification(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return CountTelefragEnemies(ctx) >= 2
                || HasImmediateTelefragPayoff(ctx, candidate != null ? candidate.ApCost : 0)
                || IsMeleeThreatened(ctx);
        }

        private static bool HasImmediateTelefragPayoff(AdventurerContext ctx, int setupApCost)
        {
            if (ctx?.Fighter == null || ctx.Enemies == null)
                return false;

            var remainingAp = Math.Max(0, ctx.Fighter.AP - setupApCost);
            if (remainingAp <= 0)
                return false;

            foreach (var spellId in TelefragConsumers)
            {
                var spell = ctx.Fighter.GetSpell(spellId);
                if (spell?.CurrentSpellLevel == null || spell.CurrentSpellLevel.ApCost > remainingAp)
                    continue;

                if (ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive() && IsTelefragged(enemy)))
                    return true;
            }

            return false;
        }

        internal static bool IsTelefragConsumer(AdventurerCandidate candidate)
        {
            return candidate != null
                && XelorTelefragTacticalRules.IsRootTelefragConsumer(candidate.SpellId);
        }

        private static bool HasReachableTelefragTarget(AdventurerContext ctx, int spellId)
        {
            if (ctx?.Enemies == null)
                return false;

            return ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && IsTelefragged(enemy));
        }

        private static bool IsTelefragged(FightActor actor)
        {
            return actor != null
                && (actor.NeedTelefragState
                    || actor.HasState(TelefragState)
                    || actor.HasState(TelefragAlternateState));
        }

        private static bool HasTelefragEnemy(AdventurerContext ctx)
        {
            return CountTelefragEnemies(ctx) > 0;
        }

        private static int CountTelefragEnemies(AdventurerContext ctx)
        {
            return ctx?.Enemies == null
                ? 0
                : ctx.Enemies.Count(enemy => enemy != null && enemy.IsAlive() && IsTelefragged(enemy));
        }

        internal static bool IsTemporalShieldWorthCasting(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (ctx == null
                || ctx.Breed != PlayableBreedEnum.Xelor
                || ctx.Fighter == null
                || candidate == null
                || candidate.SpellId != TemporalShieldSpellId)
            {
                return false;
            }

            var target = candidate.Target;
            if (target == null
                || !target.IsAlive()
                || target.HasState(TemporalShieldStateId))
            {
                return false;
            }

            var isFriendly = target.Id == ctx.Fighter.Id
                || (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Any(ally => ally != null && ally.Id == target.Id);
            return isFriendly && IsContactThreatened(ctx, target);
        }

        private static bool IsContactThreatened(AdventurerContext ctx, FightActor actor)
        {
            if (ctx?.Enemies == null || actor?.Cell == null)
                return false;

            return ctx.Enemies.Any(enemy => IsThreateningContact(actor, enemy));
        }

        private static bool IsThreateningContact(FightActor actor, FightActor enemy)
        {
            if (actor?.Cell == null
                || enemy == null
                || !enemy.IsAlive()
                || enemy.Cell == null)
            {
                return false;
            }

            var distance = actor.Position.Point.ManhattanDistanceTo(enemy.Position.Point);
            if (distance <= TemporalShieldThreatDistance)
                return true;

            // Same incoming-contact rule as the breed self-defense guard: an
            // enemy with enough AP and movement to reach the target next turn
            // is a real melee threat, not a decorative cast.
            return enemy.AP >= 5
                && distance <= Math.Max(0, enemy.MP) + 2;
        }

        private static double ScoreTemporalShieldTarget(AdventurerContext ctx, FightActor actor)
        {
            if (actor == null)
                return 0d;

            var score = IsContactThreatened(ctx, actor) ? 20d : 0d;
            if (actor.MaxLifePoints > 0)
                score += Math.Max(0d, 1d - actor.LifePoints / (double)actor.MaxLifePoints) * 30d;
            return score;
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }

        private static bool FlouHurtsEnemiesMore(AdventurerContext ctx)
        {
            if (ctx == null)
                return false;

            var enemyAp = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Sum(enemy => Math.Max(0, enemy.AP));
            var allyAp = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive())
                .Sum(ally => Math.Max(0, ally.AP));

            return enemyAp >= allyAp + 4;
        }

        private static bool HasOwnedComplice(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Monster != null
                        && summon.Monster.MonsterId == CompliceMonsterId);
        }

        private static bool ShouldUseCadran(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate?.CastCell == null || HasOwnedCadran(ctx))
                return false;

            if (HasImmediateTelefragPayoff(ctx, candidate.ApCost))
                return true;

            if (HasOwnedComplice(ctx)
                && DistanceToNearestEnemy(ctx, ctx.Fighter.Cell) >= 6)
            {
                return true;
            }

            return IsMeleeThreatened(ctx)
                && DistanceToNearestEnemy(ctx, candidate.CastCell) <= 2;
        }

        private static bool HasOwnedCadran(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Monster != null
                        && summon.Monster.MonsterId == CadranMonsterId);
        }

        private static bool BlocksAlly(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Allies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return ctx.Allies.Any(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static bool HasOwnedSummonOnCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Summons == null || cell == null)
                return false;

            return ctx.Fighter.Summons
                .OfType<SummonedMonster>()
                .Any(summon => summon != null
                    && summon.IsAlive()
                    && summon.Cell != null
                    && summon.Cell.Id == cell.Id);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }

        private static bool IsMeleeThreatened(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Enemies != null
                && ctx.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= 1);
        }

        private static bool IsProtection(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        /// <summary>
        /// Breed self-defense vocabulary, independent of the telefrag kit: a
        /// non-offensive spell that protects, heals or shields the caster (the
        /// historic blind spot: spell 13255 and any Momification-like protection).
        /// </summary>
        private static bool IsSelfDefenseSpell(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            return candidate.SpellId == 13255
                || IsProtection(candidate.Semantic) && !candidate.IsDamage;
        }

        internal static bool ShouldUseSelfDefense(
            bool hasThreat,
            bool lifeRatioAtOrBelowGuard,
            bool hasShieldAlready)
        {
            return !hasShieldAlready && (lifeRatioAtOrBelowGuard || hasThreat);
        }

        private static bool ShouldUseSelfDefense(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null)
                return false;

            var lifeRatio = fighter.MaxLifePoints <= 0
                ? 1d
                : fighter.LifePoints / (double)fighter.MaxLifePoints;
            var hasShieldAlready = IsProtection(candidate.Semantic)
                && fighter.GetBuffs(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.Id == candidate.SpellId).Any();
            return ShouldUseSelfDefense(
                IsThreatened(ctx),
                lifeRatio <= XelorSelfDefenseLifeGuard,
                hasShieldAlready);
        }

        private static bool IsThreatened(AdventurerContext ctx)
        {
            return IsMeleeThreatened(ctx)
                || HasStrongIncomingEnemy(ctx);
        }

        private static bool HasStrongIncomingEnemy(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null || ctx.Enemies == null)
                return false;

            return ctx.Enemies.Any(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Cell != null
                && enemy.AP >= 5
                && enemy.Position.Point.ManhattanDistanceTo(fighter.Position.Point)
                    <= Math.Max(0, enemy.MP) + 2);
        }

        private const double XelorSelfDefenseLifeGuard = 0.60d;
    }
}

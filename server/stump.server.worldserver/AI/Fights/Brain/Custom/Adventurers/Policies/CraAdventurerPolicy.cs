using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class CraAdventurerPolicy : AdventurerBreedPolicy
    {
        private static readonly HashSet<int> BoostSpells = new HashSet<int> { 13052, 13058 };
        private static readonly HashSet<int> PushSpells = new HashSet<int>
        {
            13055, 13072, 13083, 13051,
            13069, 13067
        };
        private static readonly HashSet<int> PmControlSpells = new HashSet<int> { 13056, 13060, 13088 };
        private static readonly HashSet<int> PaControlSpells = new HashSet<int> { 13049, 13063, 13071 };
        private static readonly HashSet<int> PoControlSpells = new HashSet<int> { 13054, 13047 };
        private static readonly HashSet<int> ChargedShotSpells = new HashSet<int> { 13053, 13057, 13074 };
        private static readonly HashSet<int> AoeDamageSpells = new HashSet<int> { 13063, 13065, 13077, 13086 };
        private static readonly HashSet<int> LifestealSpells = new HashSet<int> { 13084, 13056 };
        private static readonly HashSet<int> FallbackDamageSpells = new HashSet<int>
        {
            13049, 13069, 13053, 13056, 13057, 13060, 13062, 13063, 13065,
            13067, 13068, 13071, 13074, 13077, 13078, 13083, 13084, 13086
        };

        public CraAdventurerPolicy()
            : base(PlayableBreedEnum.Cra, "Cra kite/line policy", 6, 8, false, 18d, 18d, 0d)
        {
        }

        internal static bool IsRangeProtectionPushSpell(int spellId)
        {
            return PushSpells.Contains(spellId);
        }

        internal static bool IsRangeControlSpell(int spellId)
        {
            return PoControlSpells.Contains(spellId);
        }

        internal static bool IsLifestealSpell(int spellId)
        {
            return LifestealSpells.Contains(spellId);
        }

        public override bool ShouldForceLeaveEnemyContact(
            AdventurerContext ctx,
            int nearestEnemyDistance,
            int remainingMp)
        {
            var hasLivingEnemy = ctx?.Enemies != null
                && ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive());

            return ShouldForceLeaveEnemyContact(nearestEnemyDistance, remainingMp, hasLivingEnemy);
        }

        internal static bool ShouldForceLeaveEnemyContact(
            int nearestEnemyDistance,
            int remainingMp,
            bool hasLivingEnemy)
        {
            // A Cra must not finish a turn in visual/melee contact. This rule
            // also applies when the turn produced no cast, because a blocked
            // attack must never leave the ranged class stuck on the enemy.
            return hasLivingEnemy
                && remainingMp > 0
                && nearestEnemyDistance >= 0
                && nearestEnemyDistance <= 2;
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Enemies == null || semantic == null)
                return null;

            if (!semantic.TargetsEnemies
                && !semantic.IsOffensive
                && !semantic.IsDebuff
                && !semantic.IsControl)
            {
                return null;
            }

            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderByDescending(enemy => ScoreCraTarget(ctx, spellId, semantic, enemy))
                .ThenBy(enemy => enemy.Id);
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (candidate == null)
                return false;

            if (candidate.IsDamage && candidate.Target != null && candidate.Target == ctx?.Fighter)
            {
                reason = "cra must not self-target damaging control";
                return true;
            }

            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var nearestEnemy = NearestEnemyDistance(ctx);
            var targetDistance = DistanceToTarget(ctx, candidate.Target);
            var score = 0d;

            if (IsRangeProtectionPushSpell(candidate.SpellId))
                score += ScorePush(nearestEnemy, targetDistance);

            if (PmControlSpells.Contains(candidate.SpellId))
                score += ScorePmControl(nearestEnemy, targetDistance);

            if (PaControlSpells.Contains(candidate.SpellId))
                score += ScorePaControl(ctx, targetDistance);

            if (IsRangeControlSpell(candidate.SpellId))
                score += ScorePoControl(ctx, targetDistance);

            if (BoostSpells.Contains(candidate.SpellId))
                score += ScoreBoost(ctx, candidate);

            if (ChargedShotSpells.Contains(candidate.SpellId))
                score += ScoreChargedShot(ctx, candidate);

            if (AoeDamageSpells.Contains(candidate.SpellId))
                score += ScoreAoe(ctx, candidate);

            if (IsLifestealSpell(candidate.SpellId))
                score += ScoreLifesteal(ctx);

            if (candidate.IsDamage
                && !IsRangeProtectionPushSpell(candidate.SpellId)
                && !PmControlSpells.Contains(candidate.SpellId)
                && nearestEnemy >= 0
                && nearestEnemy <= 3)
            {
                score -= 28d;
            }

            if (FallbackDamageSpells.Contains(candidate.SpellId)
                && score <= 0d)
            {
                score += targetDistance >= 6 ? 12d : 4d;
            }

            return score;
        }

        private static double ScoreCraTarget(AdventurerContext ctx, int spellId, SpellSemantic semantic, FightActor target)
        {
            if (ctx?.Fighter == null || target == null || semantic == null)
                return 0d;

            var distance = (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
            var score = 0d;
            var damage = semantic.TotalAverageDamage;

            if (damage > 0 && target.LifePoints > 0 && damage >= target.LifePoints)
                score += 90d;

            if (distance <= 4)
                score += IsRangeProtectionPushSpell(spellId) || PmControlSpells.Contains(spellId) ? 60d : 20d;

            if (distance >= 6)
                score += IsRangeControlSpell(spellId) || PaControlSpells.Contains(spellId) ? 28d : 8d;

            if (target.MaxLifePoints > 0 && target.LifePoints >= target.MaxLifePoints * 0.65d)
                score += ChargedShotSpells.Contains(spellId) ? 25d : 0d;

            score += Math.Max(0, target.AP) * (PaControlSpells.Contains(spellId) ? 5d : 1d);
            score += Math.Max(0, target.MP) * (PmControlSpells.Contains(spellId) || IsRangeProtectionPushSpell(spellId) ? 5d : 1d);
            score -= Math.Max(0, distance - 10) * 2d;
            return score;
        }

        private static double ScorePush(int nearestEnemy, int targetDistance)
        {
            if (nearestEnemy >= 0 && nearestEnemy <= 2)
                return 82d;
            if (nearestEnemy >= 0 && nearestEnemy <= 4)
                return 54d;
            return targetDistance <= 5 ? 24d : 6d;
        }

        private static double ScorePmControl(int nearestEnemy, int targetDistance)
        {
            if (nearestEnemy >= 0 && nearestEnemy <= 4)
                return 62d;
            return targetDistance <= 7 ? 30d : 8d;
        }

        private static double ScorePaControl(AdventurerContext ctx, int targetDistance)
        {
            var target = MostDangerousEnemy(ctx);
            var ap = target != null ? Math.Max(0, target.AP) : 0;
            return ap >= 6 || targetDistance <= 8 ? 36d + ap * 2d : 8d;
        }

        private static double ScorePoControl(AdventurerContext ctx, int targetDistance)
        {
            var enemy = MostDangerousEnemy(ctx);
            if (enemy == null)
                return 0d;

            var distance = DistanceToTarget(ctx, enemy);
            if (distance >= 6 || targetDistance >= 6)
                return 44d;

            return 12d;
        }

        private static double ScoreBoost(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return 0d;

            if (ctx.Fighter.GetBuffs(entry => entry.Spell != null && entry.Spell.Id == candidate.SpellId).Any())
                return -40d;

            var distance = NearestEnemyDistance(ctx);
            if (distance >= 0 && distance <= 3)
                return candidate.SpellId == 13058 ? -20d : 4d;

            if (candidate.SpellId == 13058)
                return distance >= 7 ? 54d : 20d;

            if (candidate.SpellId == 13052)
                return HasChargedShotReady(ctx) || HasHighValueEnemy(ctx) ? 48d : 22d;

            return 0d;
        }

        private static double ScoreChargedShot(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate?.Target == null)
                return 0d;

            var value = candidate.Target.MaxLifePoints > 0
                && candidate.Target.LifePoints >= candidate.Target.MaxLifePoints * 0.45d
                ? 58d
                : 20d;

            if (HasDamageBoost(ctx))
                value += 18d;

            if (candidate.ApCost > 0 && ctx?.Fighter != null && ctx.Fighter.AP < candidate.ApCost)
                value -= 35d;

            return value;
        }

        private static double ScoreAoe(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Enemies == null || candidate?.Target == null)
                return 0d;

            var grouped = ctx.Enemies.Count(enemy => enemy != null
                && enemy.IsAlive()
                && enemy.Position.Point.ManhattanDistanceTo(candidate.Target.Position.Point) <= 2);

            return grouped >= 2 ? 34d + grouped * 6d : 0d;
        }

        private static double ScoreLifesteal(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null || ctx.Fighter.MaxLifePoints <= 0)
                return 0d;

            var ratio = ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints;
            if (ratio <= 0.45d)
                return 44d;
            if (ratio <= 0.70d)
                return 18d;

            return 0d;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (IsRangeProtectionPushSpell(candidate.SpellId))
                return "push";
            if (PmControlSpells.Contains(candidate.SpellId))
                return "pm_control";
            if (PaControlSpells.Contains(candidate.SpellId))
                return "pa_control";
            if (IsRangeControlSpell(candidate.SpellId))
                return "po_control";
            if (BoostSpells.Contains(candidate.SpellId))
                return "boost";
            if (ChargedShotSpells.Contains(candidate.SpellId))
                return "charged_shot";
            if (AoeDamageSpells.Contains(candidate.SpellId) && HasGroupedEnemies(ctx))
                return "aoe_damage";
            if (IsLifestealSpell(candidate.SpellId) && ScoreLifesteal(ctx) > 0d)
                return "lifesteal";
            if (IsRangeControl(ctx, candidate))
                return "range_control";

            return "fallback_damage";
        }

        private static bool IsRangeControl(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var nearest = NearestEnemyDistance(ctx);
            return candidate != null
                && candidate.IsDamage
                && nearest >= 0
                && nearest >= 6;
        }

        private static bool HasGroupedEnemies(AdventurerContext ctx)
        {
            if (ctx?.Enemies == null)
                return false;

            var enemies = ctx.Enemies.Where(enemy => enemy != null && enemy.IsAlive()).ToList();
            return enemies.Any(first => enemies.Any(second =>
                second != first
                && first.Position.Point.ManhattanDistanceTo(second.Position.Point) <= 2));
        }

        private static bool IsEnemy(AdventurerContext ctx, FightActor target)
        {
            if (ctx == null || target == null)
                return false;

            if (ctx.Fighter != null)
                return target.Team != ctx.Fighter.Team;

            return ctx.Enemies != null && ctx.Enemies.Contains(target);
        }

        private static bool HasChargedShotReady(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.GetBuffs(entry => entry.Spell != null && ChargedShotSpells.Contains(entry.Spell.Id)).Any();
        }

        private static bool HasDamageBoost(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.GetBuffs(entry => entry.Spell != null
                    && (entry.Spell.Id == 13052 || entry.Spell.Id == 13066 || entry.Spell.Id == 13073)).Any();
        }

        private static bool HasHighValueEnemy(AdventurerContext ctx)
        {
            return ctx?.Enemies != null
                && ctx.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.MaxLifePoints > 0
                    && enemy.LifePoints >= enemy.MaxLifePoints * 0.55d);
        }

        private static FightActor MostDangerousEnemy(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderByDescending(enemy => Math.Max(0, enemy.AP) + Math.Max(0, enemy.MP))
                .ThenBy(enemy => DistanceToTarget(ctx, enemy))
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();
        }

        private static int NearestEnemyDistance(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null || ctx.Enemies == null)
                return -1;

            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive())
                .Select(enemy => (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? -1 : distances.Min();
        }

        private static int DistanceToTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null || target == null)
                return -1;

            return (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
        }
    }
}

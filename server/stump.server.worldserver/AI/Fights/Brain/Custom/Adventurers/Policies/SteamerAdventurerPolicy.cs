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
    public sealed class SteamerAdventurerPolicy : AdventurerBreedPolicy
    {
        private static readonly HashSet<int> OffensiveTurrets = new HashSet<int> { 13829, 13864 };
        private static readonly HashSet<int> PositionTurrets = new HashSet<int> { 13831, 13859 };
        private static readonly HashSet<int> HealTurrets = new HashSet<int> { 13830, 13869 };
        private static readonly HashSet<int> UnsafeAutoTurrets = new HashSet<int> { 13864 };
        private static readonly HashSet<int> MarkSpells = new HashSet<int> { 13835, 13836, 13837, 13870, 13871, 13873 };
        private static readonly HashSet<int> ProtectionSpells = new HashSet<int> { 3216, 3217, 13849, 13863 };
        private static readonly HashSet<int> PushComboSpells = new HashSet<int> { 13819, 13821, 13825, 13824, 13865, 13872, 13876 };
        private static readonly HashSet<int> SteamerDamageSpells = new HashSet<int> { 13822 };
        private static readonly HashSet<int> FallbackDamageSpells = new HashSet<int> { 13820, 13823, 3207, 13826, 13827, 13857, 13858, 13861, 13866, 13867, 9869, 9870, 13877 };
        private const int Evolution = 13832;
        private const int Embuscade = 13835;
        private const int Gardienne = 13830;
        private const int Soupape = 13867;
        private const int OffensiveTurretPayoffRange = 8;
        private const int GuardianPayoffRange = 6;
        private const int PositionTurretPayoffRange = 6;

        public SteamerAdventurerPolicy()
            : base(PlayableBreedEnum.Steamer, "Steamer turret lane policy", 4, 7, true, 8d, 14d, 6d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (!IsSteamerTurret(spellId) || ctx?.Fighter?.Fight?.Map == null)
                return null;

            var origin = ctx.Fighter.Position.Point;
            var maxRange = Math.Max(1, Math.Min(semantic?.Range > 0 ? semantic.Range : 3, 8));
            var reachableRange = Math.Max(maxRange, maxRange + Math.Max(0, ctx.Fighter.MP));

            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && origin.ManhattanDistanceTo(new MapPoint(cell)) <= reachableRange)
                .Where(cell => HasTurretPayoff(ctx, spellId, cell))
                .OrderBy(cell => TurretPayoffDistance(ctx, spellId, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(12);
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (candidate == null)
                return false;

            if (candidate.SpellId == Evolution && !(candidate.Target is SummonedTurret))
            {
                reason = "evolution requires turret target";
                return true;
            }

            if ((candidate.SpellId == Evolution
                    || candidate.SpellId == Embuscade && !IsDirectLethal(candidate))
                && !HasMeasuredMechanicPayoff(candidate))
            {
                reason = candidate.SpellId == Evolution
                    ? "evolution has no complete winning sequence"
                    : "embuscade requires measured evolution iii payoff";
                return true;
            }

            if (UnsafeAutoTurrets.Contains(candidate.SpellId))
            {
                reason = "turret can damage allies";
                return true;
            }

            if (!IsSteamerTurret(candidate.SpellId))
                return false;

            if (!HasMeasuredMechanicPayoff(candidate))
            {
                reason = "turret needs measured non-blocking payoff";
                return true;
            }

            if (candidate.SpellId == Gardienne && EnemyCanBenefitFromGuardian(ctx, candidate.CastCell))
            {
                reason = "guardian turret would help enemies";
                return true;
            }

            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(candidate);

            if (candidate.SpellId == Evolution
                || candidate.SpellId == Embuscade
                || IsSteamerTurret(candidate.SpellId))
            {
                if (candidate.SpellId == Embuscade && IsDirectLethal(candidate))
                    return 0d;
                return HasMeasuredMechanicPayoff(candidate) ? 0d : -60d;
            }

            if (!IsSteamerTurret(candidate.SpellId))
                return ScoreNonTurretCandidate(ctx, candidate);

            return 0d;
        }

        private static bool HasMeasuredMechanicPayoff(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore > 0d;
        }

        private static bool IsDirectLethal(AdventurerCandidate candidate)
        {
            if (candidate == null || !candidate.IsDamage || candidate.EstimatedDamage <= 0)
                return false;

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            return targetLife > 0 && candidate.EstimatedDamage >= targetLife;
        }

        private static bool IsSteamerTurret(int spellId)
        {
            return OffensiveTurrets.Contains(spellId)
                || HealTurrets.Contains(spellId)
                || PositionTurrets.Contains(spellId);
        }

        private static bool HasTurretPayoff(AdventurerContext ctx, int spellId, Cell cell)
        {
            return TurretPayoffDistance(ctx, spellId, cell) >= 0;
        }

        private static int TurretPayoffDistance(AdventurerContext ctx, int spellId, Cell cell)
        {
            if (ctx == null || cell == null)
                return -1;

            if (OffensiveTurrets.Contains(spellId))
                return MinDistanceToAlive(ctx.Enemies, cell, actor => true, OffensiveTurretPayoffRange);

            if (HealTurrets.Contains(spellId))
                return MinDistanceToAlive(
                    ctx.Allies,
                    cell,
                    actor => actor != ctx.Fighter && !actor.IsSummoned() && NeedsGuardianHealing(actor),
                    GuardianPayoffRange);

            if (PositionTurrets.Contains(spellId))
                return MinDistanceToAlive(ctx.Enemies, cell, IsPositionPayoffEnemy, PositionTurretPayoffRange);

            return -1;
        }

        private static double ScoreNonTurretCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate.SpellId == Evolution)
                return 50d;

            if (MarkSpells.Contains(candidate.SpellId))
                return HasOffensiveTurret(ctx) ? 96d : HasAnyTurret(ctx) ? 58d : -24d;

            if (ProtectionSpells.Contains(candidate.SpellId))
                return HasThreatenedTurret(ctx) ? 36d : -16d;

            if (SteamerDamageSpells.Contains(candidate.SpellId))
                return 160d;

            if (PushComboSpells.Contains(candidate.SpellId))
                return HasPushPayoff(ctx) ? 24d : -8d;

            if (candidate.SpellId == Soupape && IsWoundedSteamerAlly(ctx, candidate.Target))
                return 44d;

            if (FallbackDamageSpells.Contains(candidate.SpellId))
                return HasAnyTurret(ctx) ? 70d : 130d;

            return 0d;
        }

        private static string BuildDebugReason(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (OffensiveTurrets.Contains(candidate.SpellId))
                return "turret_damage";
            if (HealTurrets.Contains(candidate.SpellId))
                return "turret_heal";
            if (PositionTurrets.Contains(candidate.SpellId))
                return "turret_position";
            if (candidate.SpellId == Evolution)
                return "evolve";
            if (MarkSpells.Contains(candidate.SpellId))
                return "special_mark";
            if (ProtectionSpells.Contains(candidate.SpellId))
                return "protect_turret";
            if (SteamerDamageSpells.Contains(candidate.SpellId))
                return "dominant_damage";
            if (PushComboSpells.Contains(candidate.SpellId))
                return "push_combo";
            if (candidate.SpellId == Soupape)
                return "heal_turret";

            return "fallback_damage";
        }

        private static bool IsWoundedSteamerAlly(AdventurerContext ctx, FightActor target)
        {
            return ctx?.Fighter != null
                && target != null
                && target.IsAlive()
                && !target.IsEnnemyWith(ctx.Fighter)
                && target.MaxLifePoints > 0
                && target.LifePoints < target.MaxLifePoints
                && !ctx.Fighter.GetBuffs(entry => entry.Spell != null && entry.Spell.Id == Soupape).Any();
        }

        private static bool HasAnyTurret(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons.OfType<SummonedTurret>().Any(entry => entry != null && entry.IsAlive());
        }

        private static bool HasOffensiveTurret(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons.OfType<SummonedTurret>().Any(entry => entry != null
                    && entry.IsAlive()
                    && SteamerTurretSnapshot.Snapshot.IsHarponneuse(entry));
        }

        private static bool HasThreatenedTurret(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Summons == null)
                return false;

            return ctx.Fighter.Summons
                .OfType<SummonedTurret>()
                .Any(turret => turret != null
                    && turret.IsAlive()
                    && turret.Cell != null
                    && MinDistanceToAlive(ctx.Enemies, turret.Cell, actor => true, 6) >= 0);
        }

        private static bool HasPushPayoff(AdventurerContext ctx)
        {
            return ctx?.Enemies != null
                && ctx.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && ctx.Fighter != null
                    && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= 6);
        }

        private static bool EnemyCanBenefitFromGuardian(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return false;

            var enemyDistance = MinDistanceToAlive(ctx.Enemies, cell, actor => true, 3);
            if (enemyDistance < 0)
                return false;

            var allyDistance = MinDistanceToAlive(
                ctx.Allies,
                cell,
                actor => actor != ctx.Fighter && !actor.IsSummoned() && NeedsGuardianHealing(actor),
                GuardianPayoffRange);

            return allyDistance < 0 || enemyDistance < allyDistance;
        }

        private static bool IsPositionPayoffEnemy(FightActor actor)
        {
            return actor != null && actor.IsAlive();
        }

        private static int MinDistanceToAlive(
            IEnumerable<FightActor> actors,
            Cell cell,
            Func<FightActor, bool> predicate,
            int maxDistance)
        {
            var best = (actors ?? Enumerable.Empty<FightActor>())
                .Where(actor => actor != null && actor.IsAlive() && predicate(actor))
                .Select(actor => (int)actor.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .Where(distance => distance <= maxDistance)
                .DefaultIfEmpty(-1)
                .Min();

            return best;
        }

        private static bool NeedsGuardianHealing(FightActor actor)
        {
            if (actor == null || actor.MaxLifePoints <= 0)
                return false;

            var missingHp = actor.MaxLifePoints - actor.LifePoints;
            var usefulMissingHp = Math.Max(120, actor.MaxLifePoints / 10);
            return missingHp >= usefulMissingHp;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class ForgelanceAdventurerPolicy : AdventurerBreedPolicy
    {
        internal const int Parade = 23386;

        private static readonly HashSet<int> LanceSpells = new HashSet<int>
        {
            23801, 23828, 23432, 23720, 23719, 23392, 23263, 23734,
            23756, 23747, 23729, 23396, 23401
        };

        private static readonly HashSet<int> MobilitySpells = new HashSet<int>
        {
            23824, 23314, 23386, 23743, 23434, 23726, 23753, 23823,
            23829, 23723, 23319, 23268
        };

        private static readonly HashSet<int> DefensiveSpells = new HashSet<int>
        {
            23330, 23826, 23838, 23834, 23846
        };

        private static readonly HashSet<int> SetupSpells = new HashSet<int>
        {
            23801, 23828, 23401, 23841, 23834, 23846
        };

        public ForgelanceAdventurerPolicy()
            : base(PlayableBreedEnum.Forgelance, "Forgelance lance/control policy", 1, 6, true, 14d, 18d, 6d)
        {
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || semantic == null)
                return null;

            if (spellId == Parade)
                return new[] { ctx.Fighter };

            if (DefensiveSpells.Contains(spellId)
                || (semantic.IsHeal && !semantic.TargetsEnemies)
                || (semantic.IsBuff && !semantic.TargetsEnemies && !semantic.IsOffensive))
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive())
                    .OrderByDescending(ally => SupportNeed(ctx, ally))
                    .ThenBy(ally => ally.Id);
            }

            if (semantic.IsOffensive || semantic.IsControl || semantic.IsDebuff)
            {
                return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => EnemyPayoff(ctx, enemy, spellId))
                    .ThenBy(enemy => enemy.Id);
            }

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            return TryRejectCandidate(ctx, null, candidate, out reason);
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            var dominant = BreedElementPriorityRegistry.GetDominantElementSpells(ctx).ToArray();
            if (candidate.IsDamage
                && DominantElementOffensePolicy.IsOffDominantElementDamage(ctx, candidate, dominant)
                && ShouldVetoNonLethalOffElement(
                    IsLethal(candidate),
                    DominantElementOffensePolicy.HasLegalDamagePlan(ctx, actions, dominant)))
            {
                reason = "forgelance non-lethal off-element damage rejected";
                return true;
            }

            if (candidate.IsDamage
                && DominantElementOffensePolicy.IsOffDominantElementDamage(ctx, candidate, dominant)
                && !IsLethal(candidate)
                && actions != null
                && !DominantElementOffensePolicy.HasLegalDamagePlan(ctx, actions, dominant))
            {
                // Do not strand the rotation when every dominant spell is
                // genuinely unavailable from the live geometry. The generic
                // execution gate still rejects off-element damage unless the
                // class owner explicitly records this tactical fallback.
                candidate.AllowOffDominantElement = true;
            }

            if (SetupSpells.Contains(candidate.SpellId) && !HasSetupPayoff(ctx, candidate))
            {
                reason = "forgelance setup has no immediate or next-turn payoff";
                return true;
            }

            if (candidate.SpellId == 23846 && !IsUnderPressure(ctx))
            {
                reason = "holmgang reserved for real pressure";
                return true;
            }

            if (candidate.SpellId == 23838 && !NeedsActiveDefense(ctx))
            {
                reason = "valkyr embrace reserved for meaningful defensive pressure";
                return true;
            }

            if (candidate.SpellId == 23834
                && (!NeedsActiveDefense(ctx) || !HasConcreteDominantOffense(ctx)))
            {
                reason = "eclipse requires pressure and a concrete dominant-element next-turn payoff";
                return true;
            }

            if (candidate.SpellId == Parade && !ShouldUseParade(ctx))
            {
                reason = "parade reserved for immediate melee pressure";
                return true;
            }

            return false;
        }

        internal static bool ShouldVetoNonLethalOffElement(bool isLethal, bool dominantLegalThisTurn)
        {
            return !isLethal && dominantLegalThisTurn;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return 0d;

            var score = 0d;
            if (candidate.IsDamage)
                score += 18d;
            if (candidate.IsControl || MobilitySpells.Contains(candidate.SpellId))
                score += IsUnderPressure(ctx) ? 34d : 12d;
            if (LanceSpells.Contains(candidate.SpellId))
                score += HasSetupPayoff(ctx, candidate) ? 28d : -18d;
            if (DefensiveSpells.Contains(candidate.SpellId) && NeedsActiveDefense(ctx))
                score += SupportNeed(ctx, candidate.Target);
            if (candidate.SpellId == 23841 && HasConcreteOffense(ctx))
                score += 26d;
            if (candidate.SpellId == 23846 && IsUnderPressure(ctx))
                score += 42d;
            if (candidate.SpellId == Parade && ShouldUseParade(ctx))
                score += 68d;

            candidate.UtilityPayoffReason = $"forgelance score={score:0.#}";
            return score;
        }

        private static bool HasSetupPayoff(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return false;
            if (candidate.EstimatedDamage > 0 || candidate.PlannedFollowUpSpellId > 0)
                return true;
            if (candidate.SpellId == 23828)
                return NeedsActiveDefense(ctx);
            if (candidate.SpellId == 23841)
                return HasConcreteOffense(ctx);
            if (candidate.SpellId == 23834)
                return NeedsActiveDefense(ctx) && HasConcreteDominantOffense(ctx);
            if (candidate.SpellId == 23846)
                return IsUnderPressure(ctx);
            if (SetupSpells.Contains(candidate.SpellId))
                return false;

            return candidate.IsControl;
        }

        private static bool HasConcreteOffense(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Spells?.Values != null
                && ctx.Fighter.Spells.Values.Any(spell =>
                {
                    var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
                    return spell != null
                        && spell.CurrentSpellLevel != null
                        && spell.CurrentSpellLevel.ApCost <= ctx.Fighter.AP
                        && semantic != null
                        && semantic.IsOffensive
                        && semantic.TotalAverageDamage > 0;
                });
        }

        private static bool HasConcreteDominantOffense(AdventurerContext ctx)
        {
            var dominant = BreedElementPriorityRegistry.GetDominantElementSpells(ctx).ToArray();
            return dominant.Length > 0 && DominantElementOffensePolicy.HasLegalDamagePlan(ctx, null, dominant);
        }

        private static bool NeedsActiveDefense(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;

            var missingLife = ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.75d;
            var closeEnemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 3);
            return missingLife || closeEnemies >= 2;
        }

        private static bool IsUnderPressure(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;
            var lowLife = ctx.Fighter.MaxLifePoints > 0
                && ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints <= 0.60d;
            var closeEnemy = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 3);
            return lowLife || closeEnemy;
        }

        internal static bool ShouldUseParade(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null)
                return false;

            // Parade protects only the next melee hit. Treat an enemy already
            // within two cells as a concrete next-action melee threat; farther
            // enemies do not justify spending 2 AP on the defensive stance.
            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 2);
        }

        private static double SupportNeed(AdventurerContext ctx, FightActor ally)
        {
            if (ally == null || !ally.IsAlive() || ally.MaxLifePoints <= 0)
                return 0d;
            var missingRatio = 1d - ally.LifePoints / (double)ally.MaxLifePoints;
            var closeThreat = (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && ally.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= 3);
            return missingRatio * 70d + closeThreat * 12d;
        }

        private static double EnemyPayoff(AdventurerContext ctx, FightActor enemy, int spellId)
        {
            if (ctx?.Fighter == null || enemy == null)
                return 0d;
            var distance = ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point);
            var score = enemy.LifePoints > 0 ? Math.Max(0d, 35d - enemy.LifePoints / 250d) : 0d;
            if (MobilitySpells.Contains(spellId) && distance <= 5)
                score += 18d;
            return score;
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            var life = candidate?.Target != null ? candidate.Target.LifePoints : candidate?.TargetLifePoints ?? 0;
            return life > 0 && candidate.EstimatedDamage >= life;
        }
    }
}

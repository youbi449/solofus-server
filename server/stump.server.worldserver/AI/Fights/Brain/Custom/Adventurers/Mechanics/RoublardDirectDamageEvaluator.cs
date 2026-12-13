using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    internal static class RoublardDirectDamageEvaluator
    {
        public static bool HasReachableDominantDamage(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Spells == null || ctx.Enemies == null)
                return false;

            var actions = new AdventurerActions(ctx);
            foreach (var spell in ctx.Fighter.Spells.Values.Where(spell => spell != null))
            {
                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!AdventurerActions.IsDirectOffensiveSpell(spell.Id, semantic)
                    || !IsDominantElementSpell(ctx, semantic))
                {
                    continue;
                }

                if (spell.CurrentSpellLevel != null && spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                    continue;

                if (ctx.Enemies.Any(enemy => IsReachableHit(ctx, actions, spell, semantic, enemy)))
                    return true;
            }

            return false;
        }

        private static bool IsReachableHit(
            AdventurerContext ctx,
            AdventurerActions actions,
            Spell spell,
            SpellSemantic semantic,
            FightActor enemy)
        {
            if (enemy == null || !enemy.IsAlive() || enemy.Cell == null)
                return false;

            var plan = actions.FindCastPlan(spell.Id, enemy);
            if (plan == null
                || actions.WouldHitAlly(spell.Id, plan.CastCell)
                || !actions.CanCastByHistory(spell.Id, plan.CastCell)
                || !actions.CanUseFallbackPlan(spell, enemy, plan)
                || !actions.WouldDamageHitTarget(
                    spell.Id,
                    enemy,
                    plan.CastCell,
                    plan.MoveCell ?? ctx.Fighter.Cell))
            {
                return false;
            }

            return SpecialSpellRuleRegistry.Instance.Allows(ctx, new AdventurerCandidate
            {
                Spell = spell,
                SpellId = spell.Id,
                Semantic = semantic,
                Target = enemy,
                CastCell = plan.CastCell,
                MoveCell = plan.MoveCell,
                MovementCost = plan.MovementCost,
                IsDamage = true,
                EstimatedDamage = semantic != null ? semantic.TotalAverageDamage : 0,
                TargetLifePoints = enemy.LifePoints,
                TargetMaxLifePoints = enemy.MaxLifePoints,
                ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0
            });
        }

        private static bool IsDominantElementSpell(AdventurerContext ctx, SpellSemantic semantic)
        {
            if (semantic?.PrimaryElement == null
                || ctx.DominantElement == AdventurerElement.Unknown
                || ctx.DominantElement == AdventurerElement.Neutral)
            {
                return true;
            }

            var spellElement = AdventurerElementResolver.FromElementType(semantic.PrimaryElement.Value);
            return spellElement == AdventurerElement.Unknown
                || spellElement == AdventurerElement.Neutral
                || spellElement == ctx.DominantElement;
        }
    }
}

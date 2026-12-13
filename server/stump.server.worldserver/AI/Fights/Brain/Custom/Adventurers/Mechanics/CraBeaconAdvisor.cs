using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class CraBeaconAdvisor : IBreedMechanicAdvisor
    {
        private const int BaliseTactique = 13079;
        private const int CriticalShooting = 13073; // Acuité Absolue
        private const int PowerfulShooting = 13052; // Tirs Puissants
        private const int DistantShooting = 13058; // Tirs Éloignés
        private const int BowSkill = 13066; // Tirs Perçants
        private const int Expiation = 13053;
        private const int Punitive = 13057;
        private static readonly int[] PushSpells = { 13055, 13072, 13083, 13051 };
        private static readonly int[] PmControlSpells = { 13056, 13060 };
        private static readonly int[] PaControlSpells = { 13063, 13049, 13071 };
        private static readonly int[] PoControlSpells = { 13054, 13047 };
        private static readonly int[] ChargedShotSpells = { 13057, 13053, 13074 };
        private static readonly int[] LifestealSpells = { 13084, 13056 };

        public PlayableBreedEnum Breed => PlayableBreedEnum.Cra;

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            // A nearby enemy has priority over the normal damage target.  If
            // we pick a distant target first, a Cra can spend all its AP on
            // shots while an adjacent summon keeps it locked in contact.
            var contactTarget = ctx?.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderBy(enemy => DistanceToTarget(ctx, enemy))
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();
            if (contactTarget != null
                && DistanceToTarget(ctx, contactTarget) <= 2
                && TryProtectRange(
                    ctx,
                    actions,
                    contactTarget,
                    DistanceToTarget(ctx, contactTarget)))
            {
                ctx.Refresh();
                return true;
            }

            var target = actions.SelectBestEnemy();
            if (target == null)
                return false;

            var distance = DistanceToTarget(ctx, target);
            var beaconCell = FindBeaconCell(ctx, target);

            if (TryReadyChargedShot(ctx, actions, target))
                return true;

            if (TryProtectRange(ctx, actions, target, distance))
                return true;

            if (TrySustain(ctx, actions, target))
                return true;

            if (TryPrepareTempoTurn(ctx, actions, target, distance))
                return true;

            if (TryChargedShot(ctx, actions, target))
                return true;

            if (TryRangedControl(ctx, actions, target, distance))
                return true;

            if (!HasOwnedBeacon(ctx)
                && beaconCell != null
                && AdventurerMechanicExecution.TryExecuteOnCell(
                    actions,
                    BaliseTactique,
                    beaconCell,
                    "advisor: cra reason=range_control place tactical beacon before damage"))
            {
                ctx.Refresh();
                actions.TryCastFirstLegalDamage("advisor: cra reason=fallback_damage damage after beacon");
                return true;
            }

            return false;
        }

        private static bool TryProtectRange(AdventurerContext ctx, AdventurerActions actions, FightActor target, int distance)
        {
            if (ctx?.Fighter == null || actions == null)
                return false;

            if (distance <= 3
                && TryExecuteKnownDamage(
                    ctx,
                    actions,
                    target,
                    PushSpells,
                    "advisor: cra reason=push keep melee away",
                    true,
                    true))
            {
                ctx.Refresh();
                return true;
            }

            if (distance <= 5 && ctx.DominantElement == AdventurerElement.Fire)
            {
                if (TryExecuteKnownDamage(ctx, actions, target, PaControlSpells, "advisor: cra reason=pa_control weaken next enemy turn", true))
                {
                    ctx.Refresh();
                    return true;
                }

                ctx.Trace?.Info("Cra", "advisor: cra reason=pa_control blocked before pm kite");
            }

            if (distance <= 5
                && TryExecuteKnownDamage(ctx, actions, target, PmControlSpells, "advisor: cra reason=pm_control kite melee", true))
            {
                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TrySustain(AdventurerContext ctx, AdventurerActions actions, FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target == null || ctx.Fighter.MaxLifePoints <= 0)
                return false;

            var ratio = ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints;
            if (ratio > 0.55d)
                return false;

            if (TryExecuteKnownDamage(ctx, actions, target, LifestealSpells, "advisor: cra reason=lifesteal recover before damage", true))
            {
                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryRangedControl(AdventurerContext ctx, AdventurerActions actions, FightActor target, int distance)
        {
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            if (target.AP >= 6
                && TryExecuteKnownDamage(ctx, actions, target, PaControlSpells, "advisor: cra reason=pa_control weaken next enemy turn", true))
            {
                ctx.Refresh();
                return true;
            }

            if (ctx.DominantElement == AdventurerElement.Fire
                && distance <= 8
                && TryExecuteKnownDamage(ctx, actions, target, PaControlSpells, "advisor: cra reason=pa_control weaken next enemy turn", true))
            {
                ctx.Refresh();
                return true;
            }

            if (ctx.DominantElement == AdventurerElement.Earth
                && distance >= 5
                && TryExecuteKnownDamage(ctx, actions, target, PmControlSpells, "advisor: cra reason=pm_control slow ranged target", true))
            {
                ctx.Refresh();
                return true;
            }

            if (distance >= 6
                && TryExecuteKnownDamage(ctx, actions, target, PoControlSpells, "advisor: cra reason=po_control weaken ranged threat", true))
            {
                ctx.Refresh();
                return true;
            }

            if (distance <= 8
                && TryExecuteKnownDamage(ctx, actions, target, PaControlSpells, "advisor: cra reason=pa_control weaken next enemy turn", true))
            {
                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool TryPrepareTempoTurn(AdventurerContext ctx, AdventurerActions actions, FightActor target, int distance)
        {
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            if (distance >= 6
                && !actions.HasBuffFromSpell(ctx.Fighter, DistantShooting)
                && AdventurerMechanicExecution.TryExecuteSelf(actions, ctx, DistantShooting, "advisor: cra reason=boost range setup"))
            {
                ctx.Refresh();
                if ((ctx.DominantElement == AdventurerElement.Water
                        || ctx.DominantElement == AdventurerElement.Air
                        || target.AP >= 6
                        || ctx.DominantElement == AdventurerElement.Earth)
                    && TryRangedControl(ctx, actions, target, distance))
                {
                    return true;
                }

                actions.TryCastFirstLegalDamage("advisor: cra reason=fallback_damage damage after range setup");
                return true;
            }

            if (target.LifePoints > target.MaxLifePoints / 3
                && !actions.HasBuffFromSpell(ctx.Fighter, PowerfulShooting)
                && AdventurerMechanicExecution.TryExecuteSelf(actions, ctx, PowerfulShooting, "advisor: cra reason=boost powerful setup"))
            {
                ctx.Refresh();
                if (TryChargedShot(ctx, actions, target))
                    return true;

                actions.TryCastFirstLegalDamage("advisor: cra reason=charged_shot damage after powerful setup");
                return true;
            }

            if (target.LifePoints > target.MaxLifePoints / 3
                && !actions.HasBuffFromSpell(ctx.Fighter, CriticalShooting)
                && AdventurerMechanicExecution.TryExecuteSelf(actions, ctx, CriticalShooting, "advisor: cra reason=boost critical setup"))
            {
                ctx.Refresh();
                if (TryChargedShot(ctx, actions, target))
                    return true;

                actions.TryCastFirstLegalDamage("advisor: cra reason=charged_shot damage after critical setup");
                return true;
            }

            if (target.LifePoints > target.MaxLifePoints / 3
                && !actions.HasBuffFromSpell(ctx.Fighter, BowSkill)
                && AdventurerMechanicExecution.TryExecuteSelf(actions, ctx, BowSkill, "advisor: cra reason=boost bow skill setup"))
            {
                ctx.Refresh();
                if (TryChargedShot(ctx, actions, target))
                    return true;

                actions.TryCastFirstLegalDamage("advisor: cra reason=fallback_damage damage after bow skill");
                return true;
            }

            return false;
        }

        private static bool TryChargedShot(AdventurerContext ctx, AdventurerActions actions, FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            if (TryReadyChargedShot(ctx, actions, target))
                return true;

            if (target.MaxLifePoints > 0 && target.LifePoints < target.MaxLifePoints * 0.30d)
                return false;

            foreach (var spellId in ChargedShotSpells)
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                if (TryExecuteKnownDamage(ctx, actions, target, new[] { spellId }, "advisor: cra reason=charged_shot preserve PA for burst", true))
                {
                    ctx.Refresh();
                    return true;
                }
            }

            return false;
        }

        private static bool TryReadyChargedShot(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            foreach (var spellId in ChargedShotSpells.Where(spellId =>
                HasChargedShotReady(ctx.Fighter, spellId)))
            {
                if (!TryExecuteKnownDamage(
                    ctx,
                    actions,
                    target,
                    new[] { spellId },
                    "advisor: cra reason=charged_shot consume ready charge",
                    true))
                {
                    continue;
                }

                ctx.Refresh();
                return true;
            }

            return false;
        }

        private static bool HasChargedShotReady(FightActor fighter, int spellId)
        {
            return fighter != null && fighter.GetBuffs(buff => buff != null
                    && buff.Spell != null
                    && buff.Spell.Id == spellId
                    && buff.Delay == 0
                    && buff.Effect != null
                    && (int)buff.Effect.EffectId == 293)
                .Any();
        }

        private static bool TryExecuteKnownDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target,
            int[] spellIds,
            string reason,
            bool allowMove,
            bool allowOffDominantElement = false)
        {
            if (ctx?.Fighter == null || actions == null || target == null || spellIds == null)
                return false;

            foreach (var spellId in spellIds)
            {
                var spell = ctx.Fighter.GetSpell(spellId);
                if (spell?.CurrentSpellLevel == null || spell.CurrentSpellLevel.ApCost > ctx.Fighter.AP)
                    continue;

                var plan = actions.FindCastPlan(spellId, target);
                if (plan == null || (!allowMove && plan.MovementCost != 0) || actions.WouldHitAlly(spellId, plan.CastCell))
                    continue;

                if (actions.Execute(new AdventurerCandidate
                {
                    SpellId = spellId,
                    Target = target,
                    CastCell = plan.CastCell,
                    MoveCell = plan.MoveCell,
                    MovementCost = plan.MovementCost,
                    IsDamage = true,
                    AllowOffDominantElement = allowOffDominantElement,
                    AllowLowPayoffMove = true,
                    EstimatedDamage = 1,
                    ApCost = (int)spell.CurrentSpellLevel.ApCost,
                    Reason = reason
                }))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasOwnedBeacon(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight == null)
                return false;

            return ctx.Fighter.Fight.GetTriggers()
                .Any(entry => entry.Caster == ctx.Fighter && entry.CastedSpell != null && entry.CastedSpell.Id == BaliseTactique);
        }

        private static int DistanceToTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx.Fighter == null || target == null)
                return 0;

            return (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
        }

        private static Cell FindBeaconCell(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter?.Fight == null || target == null)
                return null;

            var fight = ctx.Fighter.Fight;
            var origin = ctx.Fighter.Position.Point;
            const int maxRange = 8;

            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell))
                .Where(cell => origin.ManhattanDistanceTo(new MapPoint(cell)) <= maxRange)
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(target.Position.Point))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
        }
    }
}

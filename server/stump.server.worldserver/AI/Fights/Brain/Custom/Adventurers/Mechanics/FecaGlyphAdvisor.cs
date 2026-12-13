using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class FecaGlyphAdvisor : IReplanSafeMechanicAdvisor, IWholeTurnMechanicAdvisor
    {
        private const int Bastion = 12995;
        private const int Barricade = 12979;
        // Renfort (13020) is the base profile of the Ataraxie pair; 13027 is
        // the alternate variant, never learned by a companion.
        private const int Ataraxia = 13020;
        private const int FecaShield = 12982;
        private const int MiseEnGarde = 12997;
        private const int Teleglyph = 12986;
        private const double EmergencyProtectionLifeThreshold = 0.60d;

        private static readonly int[] FireGlyphs = { 12985, 13025 };
        private static readonly int[] WaterGlyphs = { 12990, 13023 };
        private static readonly int[] EarthGlyphs = { 12987, 13021 };
        private static readonly int[] AirGlyphs = { 12992, 13013 };
        private static readonly int[] CellShieldPriority = { Barricade, Bastion };
        private const int FulminantGlyph = 12992;

        internal static IEnumerable<int> GetMonoElementGlyphPriority(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return FireGlyphs;
                case AdventurerElement.Water:
                    return WaterGlyphs;
                case AdventurerElement.Earth:
                    return EarthGlyphs;
                case AdventurerElement.Air:
                    return AirGlyphs;
                default:
                    return FireGlyphs;
            }
        }

        internal static bool IsMonoElementExcludedSpell(int spellId)
        {
            return spellId == 13019;
        }

        private static bool IsManagedMonoElementGlyph(int spellId)
        {
            return FireGlyphs.Contains(spellId)
                || WaterGlyphs.Contains(spellId)
                || EarthGlyphs.Contains(spellId)
                || AirGlyphs.Any(glyph => glyph == spellId);
        }

        public PlayableBreedEnum Breed => PlayableBreedEnum.Feca;

        public bool ShouldUseWholeTurnProposal(
            AdventurerCandidate proposal,
            AdventurerTurnPlan bestSimplePlan)
        {
            if (proposal == null)
                return false;

            if (proposal.Reason != null
                && proposal.Reason.IndexOf("protect_cell_shield", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var simpleLethal = bestSimplePlan?.Actions.Any(action =>
                    action != null
                    && action.IsDamage
                    && (action.MechanicLethal
                        || action.Priority == AdventurerCandidatePriority.Kill
                        || action.TargetLifePoints > 0
                        && action.EstimatedDamage >= action.TargetLifePoints)) == true;
                return !simpleLethal && proposal.MechanicPayoffScore > 0d;
            }

            return proposal.SpellId == Teleglyph
                || IsManagedMonoElementGlyph(proposal.SpellId)
                || proposal.Reason?.IndexOf("glyph_damage", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public bool TryContribute(AdventurerContext ctx, AdventurerActions actions)
        {
            if (TryEmergencyProtection(ctx, actions))
                return true;

            if (TryContactShield(ctx, actions))
                return true;

            if (TryAnticipatedSelfShield(ctx, actions))
                return true;

            if (TryTeleglyph(ctx, actions))
                return true;

            if (TryMiseEnGarde(ctx, actions))
                return true;

            if (HasOwnedGlyph(ctx))
                return false;

            var target = actions.SelectBestEnemy();
            if (target?.Cell == null)
                return false;

            foreach (var spellId in GlyphPriority(ctx))
            {
                // Fulminant is a direct Air attack which also creates an aura.
                // Keep the enemy actor as its target so the contract engine can
                // prove both the damage element and the useful outcome.
                if (spellId == FulminantGlyph
                    && AcceptsGlyphAllyRisk(
                        GlyphEnemyPayoff(ctx, target.Cell),
                        GlyphAllyRisk(ctx, target.Cell),
                        TriggeredGlyphTargetsEnemiesOnly(spellId))
                    && AdventurerMechanicExecution.TryExecuteSpell(
                        actions,
                        spellId,
                        target,
                        GlyphReason(ctx, target.Cell),
                        true))
                {
                    return true;
                }

                foreach (var cell in GlyphCandidateCells(ctx, spellId))
                {
                    if (actions.WouldHitAlly(spellId, cell)
                        && !AcceptsGlyphAllyRisk(
                            GlyphEnemyPayoff(ctx, cell),
                            GlyphAllyRisk(ctx, cell),
                            TriggeredGlyphTargetsEnemiesOnly(spellId)))
                    {
                        ctx.Trace.Info("Feca", $"glyph_control pa_control skipped: ally risk spell#{spellId}");
                        continue;
                    }

                    if (AdventurerMechanicExecution.TryExecuteOnCell(
                        actions,
                        spellId,
                        cell,
                        GlyphReason(ctx, cell)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryMiseEnGarde(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter == null
                || actions == null
                || !actions.IsSpellKnown(MiseEnGarde)
                || !FecaAdventurerPolicy.ShouldUseMiseEnGarde(ctx))
            {
                return false;
            }

            // The special rule still proves an affordable concrete offensive
            // follow-up. This mechanic proposal only makes the already-owned
            // glyph conversion visible to the whole-turn planner, so the spell
            // cannot remain learned-but-never-considered.
            return actions.TryCastSelfBuff(
                MiseEnGarde,
                "advisor: feca reason=glyph_damage mise_en_garde owned glyph finisher",
                followUpScore: 40d);
        }

        private static bool TryTeleglyph(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight == null || actions == null)
                return false;

            var glyph = ctx.Fighter.Fight.GetTriggers()
                .OfType<Glyph>()
                .Where(entry => entry.Caster == ctx.Fighter && entry.CanBeForced)
                .Select(entry => new
                {
                    Glyph = entry,
                    EnemyCount = CountEnemiesInGlyph(ctx, entry)
                })
                .Where(entry => entry.EnemyCount >= 2)
                .OrderByDescending(entry => entry.EnemyCount)
                .ThenBy(entry => entry.Glyph.CenterCell.Id)
                .FirstOrDefault();

            if (glyph == null)
                return false;

            foreach (var cell in glyph.Glyph.GetCells()
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell))
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ThenBy(cell => cell.Id))
            {
                var plan = actions.FindCastPlanOnCell(Teleglyph, cell);
                if (plan == null || plan.MovementCost != 0)
                    continue;

                var candidate = AdventurerMechanicExecution.ToCandidate(
                    plan,
                    null,
                    $"feca teleglyph into glyph enemies={glyph.EnemyCount}");
                candidate.RequiresImmediateReplan = true;
                candidate.MechanicPayoffEvaluated = true;
                candidate.MechanicPayoffScore = glyph.EnemyCount * 100d;
                candidate.MechanicPayoffReason = "trigger several enemies in owned glyph";
                candidate.ExpectedPayoff = candidate.MechanicPayoffScore;
                var executed = actions.Execute(candidate);
                if (executed)
                {
                    ctx.Trace.Info("Feca", $"Téléglyphe cell={cell.Id} enemies_in_glyph={glyph.EnemyCount}");
                    return true;
                }
            }

            return false;
        }

        internal static bool HasTeleglyphPayoff(AdventurerContext ctx, Cell cell)
        {
            return TeleglyphEnemyCount(ctx, cell) >= 2;
        }

        internal static int TeleglyphEnemyCount(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return 0;

            return ctx.Fighter.Fight.GetTriggers()
                .OfType<Glyph>()
                .Where(entry => entry.Caster == ctx.Fighter
                    && entry.CanBeForced
                    && entry.ContainsCell(cell))
                .Select(entry => CountEnemiesInGlyph(ctx, entry))
                .DefaultIfEmpty(0)
                .Max();
        }

        private static int CountEnemiesInGlyph(AdventurerContext ctx, Glyph glyph)
        {
            if (glyph == null)
                return 0;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && glyph.ContainsCell(enemy.Cell));
        }

        internal static bool HasOwnedGlyph(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers()
                    .OfType<Glyph>()
                    .Any(entry => entry.Caster == ctx.Fighter);
        }

        private static IEnumerable<int> GlyphPriority(AdventurerContext ctx)
        {
            return GetMonoElementGlyphPriority(
                ctx == null ? AdventurerElement.Fire : ctx.DominantElement);
        }

        private static bool TryEmergencyProtection(AdventurerContext ctx, AdventurerActions actions)
        {
            var ally = actions.SelectMostDamagedAlly();
            if (ally != null
                && LifeRatio(ally) <= EmergencyProtectionLifeThreshold
                && AcceptsDirectArmor(ally, IsThreatened(ctx, ally)))
            {
                if (!actions.HasBuffFromSpell(ally, Bastion)
                    && AdventurerMechanicExecution.TryExecuteSpell(actions, Bastion, ally, "advisor: feca reason=protect_range bastion on damaged ally"))
                {
                    return true;
                }

                if (!actions.HasBuffFromSpell(ally, Barricade)
                    && AdventurerMechanicExecution.TryExecuteSpell(actions, Barricade, ally, "advisor: feca reason=protect_melee barricade on damaged ally"))
                {
                    return true;
                }
            }

            if (LifeRatio(ctx.Fighter) <= 0.45d
                && !actions.HasBuffFromSpell(ctx.Fighter, Ataraxia)
                && AdventurerMechanicExecution.TryExecuteSelf(actions, ctx, Ataraxia, "advisor: feca reason=shield emergency ataraxia"))
            {
                return true;
            }

            if (LifeRatio(ctx.Fighter) <= EmergencyProtectionLifeThreshold
                && AcceptsDirectArmor(ctx.Fighter, IsThreatened(ctx, ctx.Fighter))
                && actions.IsSpellKnown(FecaShield)
                && !actions.HasBuffFromSpell(ctx.Fighter, FecaShield)
                && actions.TryCastSelfBuff(FecaShield, "advisor: feca reason=shield rempart shield"))
            {
                return true;
            }

            // Do not wait for the first melee burst before protecting the Feca.
            // Bouclier Feca lasts two turns, so using it when an enemy is already
            // close has an immediate payoff and still leaves PA for the rotation.
            // The anticipated self-shield is contributed after the contact
            // shield so the deployment proposal is never swallowed.
            if (!IsThreatened(ctx, ctx.Fighter))
                ctx.Trace.Info("Feca", "shield skipped: no threatened target");

            return false;
        }

        private static bool TryAnticipatedSelfShield(AdventurerContext ctx, AdventurerActions actions)
        {
            return ctx?.Fighter != null
                && actions != null
                && actions.IsSpellKnown(FecaShield)
                && HasImminentMeleeThreat(ctx, ctx.Fighter)
                && !actions.HasBuffFromSpell(ctx.Fighter, FecaShield)
                && actions.TryCastSelfBuff(FecaShield, "advisor: feca reason=shield anticipate close enemy burst");
        }

        private static bool TryContactShield(AdventurerContext ctx, AdventurerActions actions)
        {
            if (ctx?.Fighter?.Fight == null || actions == null || ctx.Fighter.IsCarried())
                return false;

            foreach (var spellId in CellShieldPriority)
            {
                foreach (var cell in FecaAdventurerPolicy.SelectContactShieldCells(ctx, spellId))
                {
                    var contactAllies = CountContactAllies(ctx, cell);
                    if (contactAllies <= 0)
                        continue;

                    var plan = actions.FindCastPlanOnCell(spellId, cell);
                    if (plan == null)
                        continue;

                    var candidate = AdventurerMechanicExecution.ToCandidate(
                        actions,
                        plan,
                        null,
                        "advisor: feca reason=protect_cell_shield spell#" + spellId
                        + " allies=" + contactAllies);
                    candidate.MechanicPayoffEvaluated = true;
                    candidate.MechanicPayoffScore = FecaAdventurerPolicy.ContactShieldPayoff(ctx, cell, spellId);
                    candidate.MechanicPayoffReason = "deployed shield protects threatened contact allies";
                    return actions.Execute(candidate);
                }
            }

            return false;
        }

        private static int CountContactAllies(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return 0;

            var point = new MapPoint(cell);
            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Count(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && ally.Position.Point.ManhattanDistanceTo(point) <= 1);
        }

        private static bool AcceptsDirectArmor(FightActor target, bool isThreatened)
        {
            return FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.DirectArmor,
                HasActorTarget = target != null,
                IsActorTargetThreatened = isThreatened
            }).Accepted;
        }

        private static string GlyphReason(AdventurerContext ctx, Cell cell)
        {
            return GlyphEnemyPayoff(ctx, cell) > 0d
                ? "advisor: feca reason=glyph_damage deploy glyph before damage"
                : "advisor: feca reason=glyph_control deploy glyph before damage";
        }

        private static IEnumerable<Cell> GlyphCandidateCells(AdventurerContext ctx, int spellId)
        {
            if (ctx?.Enemies == null)
                yield break;

            var cells = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .SelectMany(enemy => GlyphCandidateCells(ctx, enemy, spellId))
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .OrderByDescending(cell => GlyphEnemyPayoff(ctx, cell))
                .ThenBy(cell => new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ThenBy(cell => cell.Id);

            foreach (var cell in cells)
                yield return cell;
        }

        private static IEnumerable<Cell> GlyphCandidateCells(AdventurerContext ctx, FightActor target, int spellId)
        {
            if (ctx?.Fighter?.Fight?.Map == null || target?.Cell == null)
                yield break;

            var fight = ctx.Fighter.Fight;
            var seen = new HashSet<short>();

            foreach (var cell in target.Position.Point.GetAdjacentCells()
                .Select(point => fight.Map.GetCell(point.CellId))
                .Where(cell => IsSafeGlyphCell(ctx, cell, spellId))
                .OrderByDescending(cell => GlyphEnemyPayoff(ctx, cell))
                .ThenBy(cell => new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point))
                .ThenBy(cell => cell.Id))
            {
                if (seen.Add(cell.Id))
                    yield return cell;
            }

            if (seen.Add(target.Cell.Id))
                yield return target.Cell;
        }

        private static bool IsSafeGlyphCell(AdventurerContext ctx, Cell cell, int spellId)
        {
            return ctx?.Fighter?.Fight != null
                && cell != null
                && cell.Walkable
                && !cell.NonWalkableDuringFight
                && ctx.Fighter.Fight.IsCellFree(cell)
                && AcceptsGlyphAllyRisk(
                    GlyphEnemyPayoff(ctx, cell),
                    GlyphAllyRisk(ctx, cell),
                    TriggeredGlyphTargetsEnemiesOnly(spellId));
        }

        // The triggered payloads for these Fire, Water and Earth glyphs use
        // target mask "A": enemies only. Control glyphs keep the ally-risk
        // check unless several enemies make the placement clearly useful.
        internal static bool TriggeredGlyphTargetsEnemiesOnly(int spellId)
        {
            return FireGlyphs.Contains(spellId)
                || WaterGlyphs.Contains(spellId)
                || EarthGlyphs.Contains(spellId);
        }

        internal static bool AcceptsGlyphAllyRisk(
            double enemyPayoff,
            double allyRisk,
            bool triggeredPayloadTargetsEnemiesOnly)
        {
            if (enemyPayoff <= 0d)
                return false;

            return triggeredPayloadTargetsEnemiesOnly
                || allyRisk <= 0d
                || enemyPayoff >= 2d;
        }

        private static double GlyphEnemyPayoff(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 0d;

            var point = new MapPoint(cell);
            return AdventurerZoneForecast.CountEnemiesInZone(ctx, point, 2)
                + AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, point, 2) * 0.5d;
        }

        private static double GlyphAllyRisk(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 0d;

            var point = new MapPoint(cell);
            return AdventurerZoneForecast.CountAlliesInZone(ctx, point, 2)
                + AdventurerZoneForecast.CountAlliesLockedInZone(ctx, point, 2);
        }

        private static bool IsThreatened(AdventurerContext ctx, FightActor actor)
        {
            if (actor?.Cell == null)
                return false;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.AP > 0
                    && enemy.Position.Point.ManhattanDistanceTo(actor.Position.Point) <= 8);
        }

        private static bool HasImminentMeleeThreat(AdventurerContext ctx, FightActor actor)
        {
            if (actor?.Cell == null)
                return false;

            foreach (var enemy in ctx?.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy == null || !enemy.IsAlive() || enemy.Cell == null)
                    continue;

                var distance = enemy.Position.Point.ManhattanDistanceTo(actor.Position.Point);
                // A Bouftou or another melee enemy may already have spent
                // AP/MP when the Feca context is built. Keep a two-step
                // threat horizon so the shield is up before the next burst
                // instead of waiting for the hit to become unavoidable.
                var reach = 4 + Math.Max(8, enemy.MP);
                if (distance <= reach)
                    return true;
            }

            return false;
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }
    }
}

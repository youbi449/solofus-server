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
    public sealed class FecaAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int Barricade = 12979;
        private const int Treve = 12980;
        private const int Rempart = 12981;
        private const int FecaShield = 12982;
        private const int Bastion = 12995;
        private const int MiseEnGarde = 12997;
        private const int Teleglyph = 12986;
        private const int Pavois = 13016;
        private const int Egide = 13018;
        // Renfort (13020) is the base profile of the Ataraxie pair; 13027 is
        // the alternate variant and is never learned by a companion, which
        // made the shield-emergency branch below unreachable.
        private const int Ataraxie = 13020;
        private const double EmergencyProtectionLifeThreshold = 0.60d;

        private static readonly HashSet<int> ProtectionSpells = new HashSet<int>
        {
            Barricade, Treve, Rempart, FecaShield, Bastion, 13009, Ataraxie
        };

        private static readonly HashSet<int> ProtectionSummonSpells = new HashSet<int>
        {
            Pavois, Egide
        };

        private static readonly HashSet<int> CellShieldSpells = new HashSet<int>
        {
            Barricade, Bastion
        };

        private static readonly HashSet<int> MultiElementOnlySpells = new HashSet<int>
        {
            13019
        };

        private static readonly HashSet<int> GlyphSpells = new HashSet<int>
        {
            12985, 13025, 12990, 13023, 12987, 13021, 12992, 13013
        };

        private static readonly HashSet<int> PaControlSpells = new HashSet<int> { 12987, 12977 };
        private static readonly HashSet<int> PmControlSpells = new HashSet<int> { 12985, 12993 };
        private static readonly HashSet<int> PoControlSpells = new HashSet<int> { 12994, 12990 };
        private static readonly HashSet<int> PositionControlSpells = new HashSet<int> { 12986, 12989, 13010, 13012 };

        private static readonly HashSet<int> FireDamageSpells = new HashSet<int> { 12978, 13014, 12993, 14436, 12985, 13025 };
        private static readonly HashSet<int> WaterDamageSpells = new HashSet<int> { 12984, 13015, 29045, 12994, 14434, 13023, 13022 };
        private static readonly HashSet<int> EarthDamageSpells = new HashSet<int> { 12983, 13017, 12977, 13008, 12987, 13021 };
        private static readonly HashSet<int> AirDamageSpells = new HashSet<int> { 12976, 13011, 13012, 13010, 12989, 12992, 13013 };

        // These 2.73 positional damage spells can put the Feca back inside
        // their area after a planned movement.  Keep the check local to the
        // Feca policy: other breeds have different intentional self-zone
        // mechanics and should keep the shared planner's rules.
        private static readonly HashSet<int> AreaDamageSelfRiskSpells =
            new HashSet<int> { 12993, 13010, 13011, 12989 };

        public FecaAdventurerPolicy()
            : base(PlayableBreedEnum.Feca, "Feca offensive damage policy", 3, 6, false, 10d, 18d, 7d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (CellShieldSpells.Contains(spellId))
                return SelectContactShieldCells(ctx, spellId);

            if (!GlyphSpells.Contains(spellId) || ctx?.Enemies == null)
                return null;

            return ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .SelectMany(enemy => GlyphCandidateCells(ctx, enemy))
                .Where(cell => HasGlyphPayoff(ctx, cell, spellId))
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .OrderByDescending(cell => GlyphEnemyPayoff(ctx, cell))
                .ThenBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(8);
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null)
                return null;

            // Mise en Garde is a range-0 self cast. Its semantic payload is
            // mostly glyph-specific state/trigger effects, so the generic
            // target classifier does not reliably expose a caster target.
            // Always expose self here; the policy/special rule below decide
            // whether the live owned-glyph/follow-up/protection conditions
            // make the cast useful or explicitly reject it.
            if (spellId == MiseEnGarde)
                return new[] { ctx.Fighter };

            // Rempart is self-centered (zone C3): the only useful target is
            // the Feca itself, and it only pays off when enemies are close
            // and allies (self included) stand inside the zone.
            if (spellId == Rempart)
            {
                return RempartPayoff(ctx) > 0d
                    ? new[] { ctx.Fighter }
                    : Enumerable.Empty<FightActor>();
            }

            if (ProtectionSpells.Contains(spellId))
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive())
                    .Where(ally => ProtectionNeed(ctx, ally, spellId) > 0d)
                    .OrderByDescending(ally => ProtectionNeed(ctx, ally, spellId))
                    .ThenBy(ally => ally.Id)
                    .Take(6);
            }

            if (PaControlSpells.Contains(spellId)
                || PmControlSpells.Contains(spellId)
                || PoControlSpells.Contains(spellId)
                || PositionControlSpells.Contains(spellId)
                || IsElementDamageSpell(spellId))
            {
                return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => EnemyThreat(ctx, enemy, spellId))
                    .ThenBy(enemy => enemy.Id);
            }

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (candidate == null)
                return false;

            if (MultiElementOnlySpells.Contains(candidate.SpellId))
            {
                reason = "multi-element Feca utility excluded from mono-element adventurer";
                return true;
            }

            if (candidate.SpellId == Teleglyph)
            {
                if (!FecaGlyphAdvisor.HasTeleglyphPayoff(ctx, candidate.CastCell))
                {
                    reason = "teleglyph needs several enemies in owned glyph";
                    return true;
                }

                return false;
            }

            if (ProtectionSummonSpells.Contains(candidate.SpellId))
            {
                if (ctx?.Fighter != null && ctx.Fighter.IsCarried())
                {
                    reason = "carried Feca must throw before deploying a protection summon";
                    return true;
                }

                var evaluation = EvaluateProtectionSummon(ctx, candidate);
                if (TryRejectProtectionSummonCandidate(candidate, evaluation, out reason))
                    return true;
            }

            if (candidate.SpellId == Treve && !HasEmergencyProtectionNeed(ctx))
            {
                reason = "treve has no emergency protection payoff";
                return true;
            }

            if (candidate.SpellId == MiseEnGarde && !FecaGlyphAdvisor.HasOwnedGlyph(ctx))
            {
                reason = "mise en garde needs owned glyph";
                return true;
            }

            if (candidate.SpellId == MiseEnGarde && HasProtectionNeed(ctx))
            {
                reason = "mise en garde would sacrifice required protection";
                return true;
            }

            if (candidate.SpellId == Rempart && RempartPayoff(ctx) <= 0d)
            {
                reason = "rempart needs close enemies and allies in zone";
                return true;
            }

            if (CellShieldSpells.Contains(candidate.SpellId) && candidate.Target == null)
            {
                var evaluation = EvaluateContactShield(ctx, candidate);
                return TryRejectProtectionSummonCandidate(candidate, evaluation, out reason);
            }

            if (ProtectionSpells.Contains(candidate.SpellId)
                && candidate.SpellId != Ataraxie
                && candidate.SpellId != Rempart)
            {
                var evaluation = EvaluateDirectArmor(ctx, candidate);
                if (!evaluation.Accepted)
                {
                    reason = evaluation.Reason;
                    return true;
                }
            }

            if (GlyphSpells.Contains(candidate.SpellId) && !MatchesDominantElement(ctx, candidate.SpellId))
            {
                reason = "glyph_control off dominant element";
                return true;
            }

            if (GlyphSpells.Contains(candidate.SpellId)
                && !HasGlyphPayoff(ctx, candidate.CastCell, candidate.SpellId))
            {
                reason = "glyph has no safe enemy payoff";
                return true;
            }

            if (RequiresStandaloneControlPayoff(candidate.SpellId)
                && ControlPayoff(ctx, candidate) <= 0d
                && candidate.EstimatedDamage <= 0)
            {
                reason = "control has no tactical payoff";
                return true;
            }

            return false;
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            if (TryRejectCandidate(ctx, candidate, out reason))
                return true;

            if (ctx?.Fighter != null
                && actions != null
                && candidate != null
                && candidate.IsDamage
                && candidate.Target != null
                && candidate.Target.Team != ctx.Fighter.Team
                && AreaDamageSelfRiskSpells.Contains(candidate.SpellId))
            {
                var finalCell = candidate.MoveCell ?? ctx.Fighter.Cell;
                var orientationOrigin = candidate.MoveCell ?? ctx.Fighter.Cell;
                if (actions.WouldDamageZoneHitCell(
                        candidate.SpellId,
                        candidate.CastCell,
                        finalCell,
                        orientationOrigin))
                {
                    reason = "Feca area damage would leave the caster in its own zone";
                    return true;
                }
            }

            reason = null;
            return false;
        }

        internal static bool RequiresStandaloneControlPayoff(int spellId)
        {
            return !GlyphSpells.Contains(spellId)
                && (PaControlSpells.Contains(spellId)
                    || PmControlSpells.Contains(spellId)
                    || PoControlSpells.Contains(spellId)
                    || PositionControlSpells.Contains(spellId));
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            if (candidate.SpellId == Teleglyph)
            {
                return 640d + FecaGlyphAdvisor.TeleglyphEnemyCount(ctx, candidate.CastCell) * 80d;
            }

            if (GlyphSpells.Contains(candidate.SpellId))
            {
                var enemyPayoff = GlyphEnemyPayoff(ctx, candidate.CastCell);
                var allyRisk = FecaGlyphAdvisor.TriggeredGlyphTargetsEnemiesOnly(candidate.SpellId)
                    ? 0d
                    : GlyphAllyRisk(ctx, candidate.CastCell);

                // An elemental glyph does not damage allies. When several
                // enemies are already in its zone, make that area hit win
                // over one simple single-target attack.
                if (FecaGlyphAdvisor.TriggeredGlyphTargetsEnemiesOnly(candidate.SpellId)
                    && enemyPayoff >= 2d)
                {
                    return 760d + enemyPayoff * 90d - allyRisk * 6d;
                }

                return 120d + enemyPayoff * 22d - allyRisk * 30d;
            }

            if (candidate.IsDamage && IsElementDamageSpell(candidate.SpellId))
                return 220d + ScoreElementDamage(ctx, candidate);

            if (candidate.SpellId == Treve)
                return HasEmergencyProtectionNeed(ctx) ? 24d : -100d;

            if (candidate.SpellId == Rempart)
                return 560d + RempartPayoff(ctx);

            if (CellShieldSpells.Contains(candidate.SpellId)
                && candidate.Target == null
                && candidate.CastCell != null)
            {
                var contactPayoff = ContactShieldPayoff(ctx, candidate.CastCell, candidate.SpellId);
                if (contactPayoff > 0d)
                    return 620d + contactPayoff * 4d;
            }

            if (ProtectionSpells.Contains(candidate.SpellId))
                return 12d + ProtectionNeed(ctx, candidate.Target, candidate.SpellId);

            if (candidate.SpellId == MiseEnGarde)
                return HasGlyphModePayoff(ctx) && !HasProtectionNeed(ctx) ? 8d : -80d;

            var control = ControlPayoff(ctx, candidate);
            if (control > 0d)
                return Math.Min(24d, control);

            return 0d;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (ProtectionSummonSpells.Contains(candidate.SpellId))
                return "protection_summon";

            if (CellShieldSpells.Contains(candidate.SpellId) && candidate.Target == null)
                return "protect_cell_shield";

            if (ProtectionSpells.Contains(candidate.SpellId))
            {
                var distance = DistanceFromFeca(ctx, candidate.Target);
                if (distance >= 5)
                    return "protect_range";
                if (candidate.SpellId == Rempart || candidate.SpellId == FecaShield || candidate.SpellId == Ataraxie)
                    return "shield";
                return "protect_melee";
            }

            if (candidate.SpellId == Teleglyph)
                return "teleglyph_glyph_damage";

            if (candidate.SpellId == MiseEnGarde)
                return "glyph_damage";

            if (GlyphSpells.Contains(candidate.SpellId))
                return GlyphEnemyPayoff(ctx, candidate.CastCell) > 0d ? "glyph_damage" : "glyph_control";

            if (candidate.IsDamage && MatchesDominantElement(ctx, candidate.SpellId))
                return "dominant_damage";

            if (PaControlSpells.Contains(candidate.SpellId))
                return "pa_control";
            if (PmControlSpells.Contains(candidate.SpellId) || PositionControlSpells.Contains(candidate.SpellId))
                return "pm_control";
            if (PoControlSpells.Contains(candidate.SpellId))
                return "po_control";

            return "fallback_damage";
        }

        private static double ProtectionNeed(AdventurerContext ctx, FightActor ally, int spellId)
        {
            if (ctx?.Fighter == null || ally == null || !ally.IsAlive())
                return 0d;

            var nearest = DistanceToNearestEnemy(ctx, ally);
            var life = LifeRatio(ally);
            var threat = 0d;
            var enemyCanAct = IsThreatened(ctx, ally);

            if (IsEmergencyProtectionSpell(spellId)
                && (!enemyCanAct || life > EmergencyProtectionLifeThreshold))
            {
                return 0d;
            }

            if (!enemyCanAct && life > 0.25d)
                return 0d;

            if (life <= 0.35d)
                threat += 90d;
            else if (life <= 0.60d)
                threat += 50d;
            else if (life <= 0.80d)
                threat += 22d;

            if (nearest >= 0 && nearest <= 2)
                threat += spellId == Bastion ? 4d : 42d;
            else if (nearest >= 5 && nearest <= 9)
                threat += spellId == Barricade ? 4d : 28d;

            if (ally == ctx.Fighter)
                threat += 12d;

            if (spellId == Treve && threat < 110d)
                return 0d;

            if (spellId == Barricade && nearest > 3)
                threat -= 26d;
            if (spellId == Bastion && nearest >= 0 && nearest <= 3)
                threat -= 22d;

            return Math.Max(0d, threat);
        }

        private static FecaTacticalEvaluation EvaluateDirectArmor(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            return FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.DirectArmor,
                HasActorTarget = candidate?.Target != null,
                IsActorTargetThreatened = candidate?.Target != null
                    && ProtectionNeed(ctx, candidate.Target, candidate.SpellId) > 0d
            });
        }

        private static FecaTacticalEvaluation EvaluateProtectionSummon(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var castCell = candidate?.CastCell;
            var protectionPayoff = ProtectionSummonPayoff(ctx, candidate?.SpellId ?? 0);
            return FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.ProtectionSummon,
                HasActorTarget = candidate?.Target != null,
                HasCastCell = castCell != null,
                IsCastCellFree = castCell != null
                    && ctx?.Fighter?.Fight != null
                    && ctx.Fighter.Fight.IsCellFree(castCell),
                HasSummonSlot = ctx?.Fighter != null && ctx.Fighter.CanSummon(),
                ProtectionPayoffScore = protectionPayoff
            });
        }

        public static bool TryRejectProtectionSummonCandidate(
            AdventurerCandidate candidate,
            FecaTacticalEvaluation evaluation,
            out string reason)
        {
            reason = null;
            if (evaluation == null || !evaluation.Accepted)
            {
                reason = evaluation?.Reason ?? "feca tactical input missing";
                return true;
            }

            FecaProtectionSummonCandidateAdapter.Apply(candidate, evaluation);
            return false;
        }

        private static FecaTacticalEvaluation EvaluateContactShield(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            var castCell = candidate?.CastCell;
            return FecaTacticalEvaluator.Evaluate(new FecaTacticalIntent
            {
                Kind = FecaTacticalIntentKind.ProtectionSummon,
                HasActorTarget = false,
                HasCastCell = castCell != null,
                IsCastCellFree = castCell != null
                    && ctx?.Fighter?.Fight != null
                    && ctx.Fighter.Fight.IsCellFree(castCell),
                HasSummonSlot = ctx?.Fighter != null && ctx.Fighter.CanSummon(),
                ProtectionPayoffScore = ContactShieldPayoff(ctx, castCell, candidate?.SpellId ?? 0)
            });
        }

        internal static IEnumerable<Cell> SelectContactShieldCells(AdventurerContext ctx, int spellId)
        {
            if (ctx?.Fighter?.Fight?.Map == null)
                yield break;

            var fight = ctx.Fighter.Fight;
            var seen = new HashSet<short>();
            var cells = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Where(ally => ProtectionNeed(ctx, ally, spellId) > 0d)
                .SelectMany(ally => ally.Position.Point.GetAdjacentCells()
                    .Select(point => fight.Map.GetCell(point.CellId))
                    .Where(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && fight.IsCellFree(cell)))
                .OrderByDescending(cell => ContactShieldPayoff(ctx, cell, spellId))
                .ThenBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id);

            foreach (var cell in cells)
            {
                if (seen.Add(cell.Id))
                    yield return cell;
            }
        }

        internal static double ContactShieldPayoff(AdventurerContext ctx, Cell cell, int spellId)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return 0d;

            var point = new MapPoint(cell);
            var payoff = 0d;
            var contactAllies = 0;
            foreach (var ally in ctx.Allies ?? Enumerable.Empty<FightActor>())
            {
                if (ally == null || !ally.IsAlive() || ally.Cell == null)
                    continue;
                if (ally.Position.Point.ManhattanDistanceTo(point) > 1)
                    continue;

                var need = ProtectionNeed(ctx, ally, spellId);
                if (need <= 0d)
                    continue;

                contactAllies++;
                payoff += need;
            }

            return contactAllies == 0 ? 0d : payoff + contactAllies * 20d;
        }

        private static double ProtectionSummonPayoff(AdventurerContext ctx, int spellId)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive())
                .Select(ally => ProtectionNeed(ctx, ally, spellId))
                .DefaultIfEmpty(0d)
                .Max();
        }

        private static double RempartPayoff(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null)
                return 0d;

            // Rempart is self-centered (zone C3): it only pays off when
            // enemies are closing in and allies (self included) stand
            // inside the zone. The 3-cell threat range matches the utility
            // evaluator's own threat definition.
            var nearestEnemy = DistanceToNearestEnemy(ctx, ctx.Fighter);
            if (nearestEnemy < 0 || nearestEnemy > 3)
                return 0d;

            var origin = ctx.Fighter.Position.Point;
            var alliesCovered = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Count(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && ally.Position.Point.ManhattanDistanceTo(origin) <= 3);
            if (alliesCovered <= 0)
                return 0d;

            return 40d + alliesCovered * 30d + Math.Max(0, 3 - nearestEnemy) * 10d;
        }

        private static bool IsEmergencyProtectionSpell(int spellId)
        {
            return spellId == Rempart || spellId == Bastion || spellId == FecaShield;
        }

        private static bool HasProtectionNeed(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ProtectionNeed(ctx, ally, FecaShield) >= 40d);
        }

        private static bool HasEmergencyProtectionNeed(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ProtectionNeed(ctx, ally, Treve) > 0d);
        }

        private static double ControlPayoff(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var enemy = candidate?.Target;
            if (ctx?.Fighter == null || enemy == null || !enemy.IsAlive())
                return 0d;

            var distance = DistanceFromFeca(ctx, enemy);
            var score = 0d;

            if (PaControlSpells.Contains(candidate.SpellId))
                score += enemy.AP >= 4 ? 68d + enemy.AP * 4d : 12d;

            if (PmControlSpells.Contains(candidate.SpellId))
                score += distance >= 0 && distance <= 5 ? 76d : 18d;

            if (PoControlSpells.Contains(candidate.SpellId))
                score += distance >= 5 ? 68d : 12d;

            if (PositionControlSpells.Contains(candidate.SpellId))
                score += distance >= 0 && distance <= 4 ? 58d : 8d;

            return score;
        }

        private static bool HasGlyphPayoff(AdventurerContext ctx, Cell cell)
        {
            return HasGlyphPayoff(ctx, cell, 0);
        }

        private static bool HasGlyphPayoff(AdventurerContext ctx, Cell cell, int spellId)
        {
            return FecaGlyphAdvisor.AcceptsGlyphAllyRisk(
                GlyphEnemyPayoff(ctx, cell),
                GlyphAllyRisk(ctx, cell),
                FecaGlyphAdvisor.TriggeredGlyphTargetsEnemiesOnly(spellId));
        }

        private static bool HasGlyphModePayoff(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .SelectMany(enemy => GlyphCandidateCells(ctx, enemy))
                .Any(cell => GlyphEnemyPayoff(ctx, cell) >= 2 && HasGlyphPayoff(ctx, cell));
        }

        internal static bool ShouldUseMiseEnGarde(AdventurerContext ctx)
        {
            return ShouldUseMiseEnGarde(
                FecaGlyphAdvisor.HasOwnedGlyph(ctx),
                HasProtectionNeed(ctx));
        }

        internal static bool ShouldUseMiseEnGarde(bool hasOwnedGlyph, bool hasProtectionNeed)
        {
            // A live owned glyph is the board payoff. Do not require the
            // separate glyph-placement forecast here: Mise en Garde boosts and
            // triggers glyphs that are already on the board. The special-rule
            // registry independently requires an affordable concrete offensive
            // follow-up, while the policy keeps urgent protection authoritative.
            return hasOwnedGlyph && !hasProtectionNeed;
        }

        private static IEnumerable<Cell> GlyphCandidateCells(AdventurerContext ctx, FightActor enemy)
        {
            if (ctx?.Fighter?.Fight?.Map == null || enemy?.Cell == null)
                yield break;

            var fight = ctx.Fighter.Fight;
            var seen = new HashSet<short>();

            foreach (var cell in enemy.Position.Point.GetAdjacentCells()
                .Select(point => fight.Map.GetCell(point.CellId))
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell))
                .OrderByDescending(cell => GlyphEnemyPayoff(ctx, cell))
                .ThenBy(cell => ctx.Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id))
            {
                if (seen.Add(cell.Id))
                    yield return cell;
            }

            if (seen.Add(enemy.Cell.Id))
                yield return enemy.Cell;
        }

        private static double GlyphEnemyPayoff(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 0d;

            var point = new MapPoint(cell);
            // Enemies standing in the zone count full; enemies able to step
            // into it before their turn ends count as future payoff.
            return AdventurerZoneForecast.CountEnemiesInZone(ctx, point, 2)
                + AdventurerZoneForecast.CountEnemiesAbleToEnterZone(ctx, point, 2) * 0.5d;
        }

        private static double GlyphAllyRisk(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 0d;

            var point = new MapPoint(cell);
            // Allies that already played this round cannot leave the zone
            // anymore: they will eat it at their next turn, count them twice.
            return AdventurerZoneForecast.CountAlliesInZone(ctx, point, 2)
                + AdventurerZoneForecast.CountAlliesLockedInZone(ctx, point, 2);
        }

        private static double ScoreElementDamage(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            var score = 8d;
            if (MatchesDominantElement(ctx, candidate.SpellId))
                score += 30d;

            if (candidate.IsDamage && candidate.EstimatedDamage > 0)
                score += Math.Min(40d, candidate.EstimatedDamage / 8d);

            if (GlyphSpells.Contains(candidate.SpellId))
                score += 10d;

            return score;
        }

        private static bool IsElementDamageSpell(int spellId)
        {
            return FireDamageSpells.Contains(spellId)
                || WaterDamageSpells.Contains(spellId)
                || EarthDamageSpells.Contains(spellId)
                || AirDamageSpells.Contains(spellId);
        }

        private static bool MatchesDominantElement(AdventurerContext ctx, int spellId)
        {
            switch (ctx != null ? ctx.DominantElement : AdventurerElement.Unknown)
            {
                case AdventurerElement.Fire:
                    return FireDamageSpells.Contains(spellId);
                case AdventurerElement.Water:
                    return WaterDamageSpells.Contains(spellId);
                case AdventurerElement.Earth:
                    return EarthDamageSpells.Contains(spellId);
                case AdventurerElement.Air:
                    return AirDamageSpells.Contains(spellId);
                default:
                    return false;
            }
        }

        private static double EnemyThreat(AdventurerContext ctx, FightActor enemy, int spellId)
        {
            if (enemy == null)
                return 0d;

            var distance = DistanceFromFeca(ctx, enemy);
            var score = enemy.LifePoints > 0 ? Math.Min(40d, enemy.LifePoints / 80d) : 0d;
            score += Math.Max(0, enemy.AP) * (PaControlSpells.Contains(spellId) ? 8d : 2d);
            score += Math.Max(0, enemy.MP) * (PmControlSpells.Contains(spellId) || PositionControlSpells.Contains(spellId) ? 8d : 2d);

            if (distance >= 0 && distance <= 3)
                score += 35d;
            else if (distance >= 4)
                score += PoControlSpells.Contains(spellId) ? 32d : 8d;

            return score;
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, FightActor actor)
        {
            if (actor?.Cell == null)
                return -1;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)enemy.Position.Point.ManhattanDistanceTo(actor.Position.Point))
                .DefaultIfEmpty(-1)
                .Min();
        }

        private static bool IsThreatened(AdventurerContext ctx, FightActor actor)
        {
            if (actor?.Cell == null)
                return false;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    // Keep the protection evaluator aligned with the mechanic
                    // advisor: the enemy may have spent AP/MP in the current
                    // timeline while still reaching the target next turn.
                    && enemy.Position.Point.ManhattanDistanceTo(actor.Position.Point)
                        <= 4 + Math.Max(8, enemy.MP));
        }

        private static int DistanceFromFeca(AdventurerContext ctx, FightActor actor)
        {
            return ctx?.Fighter?.Cell == null || actor?.Cell == null
                ? -1
                : (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(actor.Position.Point);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }
    }
}

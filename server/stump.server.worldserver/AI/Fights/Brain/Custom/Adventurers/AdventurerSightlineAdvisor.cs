using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes.Set;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    internal enum AdventurerSightlinePlacementKind
    {
        MovingFighter,
        PlacedActor
    }

    internal sealed class AdventurerSightlineOpportunity
    {
        public AdventurerSightlineOpportunity(
            MapPoint from,
            MapPoint to,
            bool hasUsefulAction,
            bool openWithCasterPresent,
            bool openWithoutCaster)
        {
            From = from;
            To = to;
            HasUsefulAction = hasUsefulAction;
            OpenWithCasterPresent = openWithCasterPresent;
            OpenWithoutCaster = openWithoutCaster;
        }

        public MapPoint From { get; }
        public MapPoint To { get; }
        public bool HasUsefulAction { get; }
        public bool OpenWithCasterPresent { get; }
        public bool OpenWithoutCaster { get; }
    }

    internal sealed class AdventurerSightlineEvaluation
    {
        public AdventurerSightlineEvaluation(int usefulSightlines, int blockedSightlines, double score)
        {
            UsefulSightlines = usefulSightlines;
            BlockedSightlines = blockedSightlines;
            Score = score;
        }

        public int UsefulSightlines { get; }
        public int BlockedSightlines { get; }
        public double Score { get; }
    }

    /// <summary>
    /// Scores cells against currently useful ally-to-enemy sightlines. A line
    /// only matters when the ally owns a legal spell with a useful hostile
    /// effect. Movement ignores the moving fighter's old body; placing a
    /// summon keeps the caster as a possible blocker.
    /// </summary>
    public static class AdventurerSightlineAdvisor
    {
        private const int MaximumAllies = 8;
        private const int MaximumEnemies = 8;
        private const int MaximumUsefulSpellsPerAlly = 64;
        private const double PreservedSightlineBonus = 8d;
        private const double BlockedSightlinePenalty = 24d;
        private const double MaximumPreservationBonus = 24d;
        private const double MaximumBlockingPenalty = 72d;

        private static readonly ConditionalWeakTable<AdventurerAnalysisCache, SightlineSnapshot>
            s_snapshots = new ConditionalWeakTable<AdventurerAnalysisCache, SightlineSnapshot>();

        public static int CountBlockedAllySightlines(AdventurerContext ctx, Cell candidate)
        {
            return EvaluatePlacement(ctx, candidate, AdventurerSightlinePlacementKind.MovingFighter)
                .BlockedSightlines;
        }

        internal static double ScorePlacement(
            AdventurerContext ctx,
            Cell candidate,
            AdventurerSightlinePlacementKind placementKind)
        {
            return EvaluatePlacement(ctx, candidate, placementKind).Score;
        }

        private static AdventurerSightlineEvaluation EvaluatePlacement(
            AdventurerContext ctx,
            Cell candidate,
            AdventurerSightlinePlacementKind placementKind)
        {
            if (ctx?.Fighter?.Fight?.Map == null
                || candidate == null
                || ctx.AnalysisCache == null
                || ctx.Allies == null
                || ctx.Enemies == null)
            {
                return new AdventurerSightlineEvaluation(0, 0, 0d);
            }

            var snapshot = s_snapshots.GetValue(ctx.AnalysisCache, ignored => BuildSnapshot(ctx));
            return EvaluatePlacement(snapshot.Opportunities, candidate.Id, placementKind);
        }

        internal static AdventurerSightlineEvaluation EvaluatePlacement(
            IEnumerable<AdventurerSightlineOpportunity> opportunities,
            short candidateCellId,
            AdventurerSightlinePlacementKind placementKind)
        {
            var useful = (opportunities ?? Enumerable.Empty<AdventurerSightlineOpportunity>())
                .Where(opportunity => opportunity != null
                    && opportunity.HasUsefulAction
                    && (placementKind == AdventurerSightlinePlacementKind.MovingFighter
                        ? opportunity.OpenWithoutCaster
                        : opportunity.OpenWithCasterPresent))
                .ToList();
            var blocked = useful.Count(opportunity => opportunity.From != null
                && opportunity.To != null
                && candidateCellId != opportunity.From.CellId
                && candidateCellId != opportunity.To.CellId
                && IsCellOnSightline(opportunity.From, opportunity.To, candidateCellId));
            var preserved = Math.Max(0, useful.Count - blocked);
            var score = Math.Min(MaximumPreservationBonus, preserved * PreservedSightlineBonus)
                - Math.Min(MaximumBlockingPenalty, blocked * BlockedSightlinePenalty);

            return new AdventurerSightlineEvaluation(useful.Count, blocked, score);
        }

        internal static bool IsCellOnSightline(MapPoint from, MapPoint to, short cellId)
        {
            if (from == null || to == null || from == to)
                return false;

            return new LineSet(from, to)
                .EnumerateValidPoints()
                .Any(point => point != null && point.CellId == cellId);
        }

        private static SightlineSnapshot BuildSnapshot(AdventurerContext ctx)
        {
            var opportunities = new List<AdventurerSightlineOpportunity>();
            if (ctx?.Fighter?.Fight == null || ctx.Allies == null || ctx.Enemies == null)
                return new SightlineSnapshot(opportunities);

            var fight = ctx.Fighter.Fight;
            var self = ctx.Fighter;
            foreach (var ally in ctx.Allies
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null && ally.Id != self.Id)
                .Take(MaximumAllies))
            {
                var usefulSpells = GetUsefulLosSpells(ally).ToArray();
                if (usefulSpells.Length == 0)
                    continue;

                var from = ally.Position.Point;
                if (from == null)
                    continue;

                foreach (var enemy in ctx.Enemies
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                    .Take(MaximumEnemies))
                {
                    var to = enemy.Position.Point;
                    if (to == null || from == to)
                        continue;

                    if (!usefulSpells.Any(spell => CanUseSpellOnEnemyIgnoringSightline(ally, spell, enemy)))
                        continue;

                    opportunities.Add(new AdventurerSightlineOpportunity(
                        from,
                        to,
                        true,
                        fight.CanBeSeen(from, to, false),
                        fight.CanBeSeen(from, to, false, self)));
                }
            }

            return new SightlineSnapshot(opportunities);
        }

        private static IEnumerable<Spell> GetUsefulLosSpells(FightActor ally)
        {
            return (ally?.Spells?.Values ?? Enumerable.Empty<Spell>())
                .Where(spell => spell != null)
                .Select(spell => new { Spell = spell, Semantic = spell.Semantic ?? SpellSemanticCache.Get(spell) })
                .Where(entry => entry.Semantic != null
                    && entry.Semantic.NeedsLos
                    && entry.Semantic.TargetsEnemies
                    && (entry.Semantic.IsAttack
                        || entry.Semantic.IsDebuff
                        || entry.Semantic.IsControl
                        || entry.Semantic.IsMovement))
                .OrderBy(entry => entry.Spell.Id)
                .Take(MaximumUsefulSpellsPerAlly)
                .Select(entry => entry.Spell);
        }

        private static bool CanUseSpellOnEnemyIgnoringSightline(
            FightActor ally,
            Spell spell,
            FightActor enemy)
        {
            if (ally == null || spell == null || enemy?.Cell == null)
                return false;

            var cast = new SpellCastInformations(ally, spell, enemy.Cell)
            {
                BypassedConditions = new[]
                {
                    SpellCastResult.CANNOT_PLAY,
                    SpellCastResult.NO_LOS,
                    SpellCastResult.UNWALKABLE_CELL
                },
                Silent = true
            };
            return ally.CanCastSpell(cast) == SpellCastResult.OK;
        }

        private sealed class SightlineSnapshot
        {
            public SightlineSnapshot(IEnumerable<AdventurerSightlineOpportunity> opportunities)
            {
                Opportunities = (opportunities ?? Enumerable.Empty<AdventurerSightlineOpportunity>()).ToArray();
            }

            public IReadOnlyList<AdventurerSightlineOpportunity> Opportunities { get; }
        }
    }
}

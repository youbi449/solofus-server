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
    public sealed class PandawaAdventurerPolicy : AdventurerBreedPolicy
    {
        // Paume Explosive (12781) is the base profile of the Distillation
        // pair; 12815 is the alternate variant, never learned by a companion,
        // so the area-targeting branch below was unreachable.
        private const int Distillation = 12781;
        private const int Picole = 12780;
        private const int Souillure = 12792;
        private const int SoberState = 3531;
        private const int DrunkState = 498;

        private static readonly HashSet<int> StateGatedAirDamageSpells = new HashSet<int>
        {
            12782, // Schnaps
            12784, // Souffle Alcoolisé
            12807, // Engourdissement
            12814  // Nausée
        };

        private static readonly HashSet<int> StructurallyUnusableDamageSpells = new HashSet<int>
        {
            12791 // Ethylo: its 2.73 damage branch requires an unreachable enemy state.
        };

        public PandawaAdventurerPolicy()
            : base(PlayableBreedEnum.Pandawa, "Pandawa placement control policy", 3, 5, false, 14d, 10d, 4d)
        {
        }

        public override bool UsesCellTargeting(int spellId, SpellSemantic semantic)
        {
            return spellId == PandawaMechanicAdvisor.Karcham
                || spellId == PandawaMechanicAdvisor.Chamrak
                || spellId == Distillation;
        }

        public override IEnumerable<FightActor> SelectActorTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            if (IsStateToggleSpell(spellId)
                && ShouldCastStateToggle(ctx, spellId))
            {
                // Bombance is a self-cast state opener. Its raw target mask
                // contains both ally and enemy branches, so the generic
                // hostile-target selector can otherwise build a plan against
                // an enemy cell even though the spell has range zero.
                return ctx.Fighter == null
                    ? null
                    : new[] { ctx.Fighter };
            }

            if (ctx?.Enemies == null
                || semantic == null
                || !AdventurerActions.IsDirectOffensiveSpell(spellId, semantic))
            {
                return null;
            }

            var enemies = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList();
            var finishable = enemies
                .Where(IsFinishableTarget)
                .ToList();
            if (finishable.Count == 0)
                return null;

            // Keep the normal planner ordering when no target is close to
            // death. Once one is in the finishing window, expose it first so
            // the per-spell candidate cap cannot hide it behind a larger but
            // semantically overestimated burst on another enemy.
            return finishable
                .Concat(enemies.Where(enemy => !finishable.Contains(enemy)))
                .ToList();
        }

        public override IEnumerable<Cell> SelectCellTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            // Karcham has two modes: actor target for carry, cell target for
            // throw. Only the advisor knows which mode is useful and safe.
            if (spellId == PandawaMechanicAdvisor.Karcham
                || spellId == PandawaMechanicAdvisor.Chamrak)
                return new Cell[0];

            if (spellId != Distillation
                || ctx?.Fighter?.Fight?.Map == null)
            {
                return null;
            }

            if (!ctx.Fighter.HasState(3531) && !ctx.Fighter.HasState(498))
                return new Cell[0];

            // Distillation is a G1 area with NeedTakenCell: it must be
            // centred on an occupied enemy cell. Searching free centres
            // makes every plan fail with CELL_NOT_FREE, so retain only
            // live-enemy cells that hit an enemy and no ally.
            var actions = new AdventurerActions(ctx);
            var origin = ctx.Fighter.Position.Point;
            var rankedCells = ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && IsLiveEnemyCell(ctx, cell))
                .Select(cell => new
                {
                    Cell = cell,
                    Enemies = actions.GetDamageZoneEnemies(Distillation, cell)
                })
                .Where(entry => entry.Enemies.Count > 0
                    && !actions.WouldHitAlly(Distillation, entry.Cell))
                .OrderByDescending(entry => entry.Enemies.Count)
                .ThenByDescending(entry => entry.Enemies.Sum(enemy => enemy.LifePoints))
                .ThenBy(entry => origin.ManhattanDistanceTo(new MapPoint(entry.Cell)))
                .ThenBy(entry => entry.Cell.Id)
                .Take(16)
                .Select(entry => entry.Cell)
                .ToList();
            var cells = rankedCells
                .Where(cell => actions.FindCastPlanOnCell(Distillation, cell) != null)
                .ToList();
            return cells;
        }

        internal static bool IsLiveEnemyCell(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Fighter?.Fight == null || cell == null)
                return false;

            var actor = ctx.Fighter.Fight.GetOneFighter(cell);
            return actor != null && actor.IsAlive() && actor.Team != ctx.Fighter.Team;
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (candidate == null)
                return false;

            if (candidate.IsDamage
                && IsStructurallyUnusableDamageSpell(candidate.SpellId))
            {
                reason = "Pandawa Ethylo damage requires an unreachable enemy state";
                return true;
            }

            // Bombance is the state opener for Distillation. The generic
            // mechanic verifier cannot see the next replan after the state
            // changes, so keep this setup when a real Water payoff remains.
            if (IsStateToggleSpell(candidate.SpellId)
                && ShouldCastStateToggle(ctx, candidate.SpellId))
            {
                return false;
            }

            if (!IsOwnedMechanic(candidate.SpellId))
                return false;

            var verified = candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore > 0d
                && candidate.PlannedSetupSpellId == candidate.SpellId
                && candidate.PlannedFollowUpSpellId > 0
                && candidate.PlannedFollowUpApCost > 0
                && candidate.ExpectedPayoff > 0d
                && (candidate.SpellId != PandawaMechanicAdvisor.Karcham
                    && candidate.SpellId != PandawaMechanicAdvisor.Chamrak
                    || candidate.Target != null
                    || candidate.CastCell != null);
            if (verified)
                return false;

            reason = (candidate.SpellId == PandawaMechanicAdvisor.Karcham
                    || candidate.SpellId == PandawaMechanicAdvisor.Chamrak)
                && !candidate.MechanicPayoffEvaluated
                && candidate.MechanicPayoffScore <= 0d
                && !string.IsNullOrWhiteSpace(candidate.Reason)
                    ? candidate.Reason
                    : "pandawa mechanic needs a verified tactical gain";
            return true;
        }

        public override double ScoreCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate)
        {
            if (candidate != null && IsStateToggleSpell(candidate.SpellId))
            {
                if (ShouldOpenDrunkState(ctx))
                    return 160d;

                if (ShouldReturnSoberState(ctx))
                    return 150d;
            }

            return 0d;
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            if (TryRejectCandidate(ctx, candidate, out reason))
                return true;

            // Souillure is a utility cast. When a direct hit is already legal
            // from the current cell, do not spend the attack window on a
            // no-damage replan before that hit.
            if (candidate?.SpellId == Souillure)
            {
                var directChoice = actions?.FindBestLegalDirectDamageOpportunity();
                if (directChoice?.Plan != null && directChoice.Plan.MovementCost == 0)
                {
                    reason = "Pandawa direct damage opportunity has priority over Souillure";
                    return true;
                }
            }

            if (candidate != null
                && IsStateToggleSpell(candidate.SpellId)
                && ShouldCastStateToggle(ctx, candidate.SpellId))
            {
                // The semantic importer sees Bombance's trigger branches as
                // control because its raw mask contains both state paths.
                // At runtime this candidate is a self-state setup, not an
                // enemy control spell; carry the verified payoff through the
                // generic utility gate.
                candidate.IsControl = false;
                candidate.IsBuff = true;
                candidate.IsSetup = true;
                candidate.MechanicPayoffEvaluated = true;
                candidate.PlannedSetupSpellId = candidate.SpellId;
                candidate.PlannedSetupApCost = candidate.ApCost;

                if (ShouldReturnSoberState(ctx))
                {
                    candidate.MechanicPayoffScore = System.Math.Max(candidate.MechanicPayoffScore, 150d);
                    candidate.MechanicPayoffReason = candidate.SpellId == Picole
                        ? "Picole returns the Pandawa to Sobre and grants 1 MP"
                        : "Bombance returns the Pandawa to Sobre and refunds 1 AP";
                    candidate.FollowUpScore = System.Math.Max(candidate.FollowUpScore, 150d);
                    candidate.ExpectedPayoff = System.Math.Max(candidate.ExpectedPayoff, 150d);
                }
                else
                {
                    candidate.MechanicPayoffScore = System.Math.Max(candidate.MechanicPayoffScore, 160d);
                    candidate.MechanicPayoffReason = "Bombance opens the verified Distillation state branch";
                    candidate.FollowUpScore = System.Math.Max(candidate.FollowUpScore, 160d);
                    candidate.ExpectedPayoff = System.Math.Max(candidate.ExpectedPayoff, 160d);
                    candidate.PlannedFollowUpSpellId = Distillation;
                    candidate.PlannedFollowUpApCost = 4;
                }
            }

            // In 2.73 these four Air attacks only enter their damage branch
            // while Pandawa is Sobre (3531) or Saoul (498). The generic
            // semantic score cannot observe the caster criterion and used to
            // spend a turn on a zero-damage cast before repeating Souillure.
            if (candidate != null
                && candidate.IsDamage
                && StateGatedAirDamageSpells.Contains(candidate.SpellId)
                && ctx?.Fighter != null
                && !ctx.Fighter.HasState(3531)
                && !ctx.Fighter.HasState(498))
            {
                reason = "Pandawa state-gated Air damage requires the live Sobre or Saoul state";
                return true;
            }

            reason = null;
            return false;
        }

        public override bool AllowsFallbackDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (candidate != null
                && candidate.IsDamage
                && IsStructurallyUnusableDamageSpell(candidate.SpellId))
            {
                ctx?.Trace?.Info(
                    "Pandawa",
                    $"fallback spell#{candidate.SpellId} skipped: damage branch requires an unreachable enemy state");
                return false;
            }

            // The direct-damage oracle and the last-resort executor both use
            // this hook. Keeping the 2.73 state contract here prevents a
            // generic fallback from advertising Engourdissement, Schnaps,
            // Souffle Alcoolisé or Nausée while the live fighter is neither
            // Sobre nor Saoul.
            if (candidate != null
                && candidate.IsDamage
                && StateGatedAirDamageSpells.Contains(candidate.SpellId)
                && !PandawaMechanicAdvisor.IsStateGatedAirDamageReady(ctx, candidate.SpellId))
            {
                ctx?.Trace?.Info(
                    "Pandawa",
                    $"fallback spell#{candidate.SpellId} skipped: state-gated Air damage requires Sobre or Saoul");
                return false;
            }

            return true;
        }

        private static bool IsOwnedMechanic(int spellId)
        {
            return spellId == PandawaMechanicAdvisor.Karcham
                || spellId == PandawaMechanicAdvisor.Chamrak
                || spellId == PandawaMechanicAdvisor.Stabilisation
                || spellId == PandawaMechanicAdvisor.Bombance
                || spellId == Picole
                || spellId == PandawaMechanicAdvisor.Pandanlku;
        }

        private static bool ShouldOpenDrunkState(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null
                || ctx.Fighter.HasState(SoberState)
                || ctx.Fighter.HasState(DrunkState)
                || (ctx.Fighter.GetSpell(PandawaMechanicAdvisor.Bombance) == null
                    && ctx.Fighter.GetSpell(Picole) == null)
                || ctx.Fighter.GetSpell(Distillation) == null)
            {
                return false;
            }

            return HasLiveEnemy(ctx);
        }

        private static bool ShouldReturnSoberState(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null
                || !ctx.Fighter.HasState(DrunkState)
                || (ctx.Fighter.GetSpell(PandawaMechanicAdvisor.Bombance) == null
                    && ctx.Fighter.GetSpell(Picole) == null))
            {
                return false;
            }

            return HasLiveEnemy(ctx);
        }

        private static bool ShouldCastStateToggle(AdventurerContext ctx, int spellId)
        {
            return IsStateToggleSpell(spellId)
                && ctx?.Fighter?.GetSpell(spellId) != null
                && (ShouldOpenDrunkState(ctx) || ShouldReturnSoberState(ctx));
        }

        internal static bool IsStateToggleSpell(int spellId)
        {
            return spellId == PandawaMechanicAdvisor.Bombance || spellId == Picole;
        }

        internal static bool IsStructurallyUnusableDamageSpell(int spellId)
        {
            return StructurallyUnusableDamageSpells.Contains(spellId);
        }

        private static bool HasLiveEnemy(AdventurerContext ctx)
        {
            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null);
        }

        private static bool IsFinishableTarget(FightActor enemy)
        {
            if (enemy == null || !enemy.IsAlive() || enemy.LifePoints <= 0)
                return false;

            var relativeThreshold = enemy.MaxLifePoints > 0
                ? enemy.MaxLifePoints / 20
                : 0;
            return enemy.LifePoints <= System.Math.Max(1000, relativeThreshold);
        }
    }
}

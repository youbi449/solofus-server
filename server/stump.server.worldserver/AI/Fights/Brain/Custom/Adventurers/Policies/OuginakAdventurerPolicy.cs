using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class OuginakAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int PreyState = 516;
        private const int Prey = 13748;
        private const int Gibier = 13786;
        private const double PreyLockBonus = 10d;

        public OuginakAdventurerPolicy()
            : base(PlayableBreedEnum.Ouginak, "Ouginak prey lock policy", 2, 4, true, 18d, 8d, 0d)
        {
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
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
            if (ctx == null || candidate == null)
                return false;

            if ((candidate.SpellId == Prey || candidate.SpellId == Gibier)
                && (candidate.IntentSource == null
                    || candidate.IntentSource.IndexOf(
                        "Ouginak:controller",
                        StringComparison.OrdinalIgnoreCase) < 0))
            {
                reason = "ouginak mark is owned by controller";
                return true;
            }

            if (TryRejectActionBeforePreyMark(ctx, actions, candidate, out reason))
                return true;

            if (TryRejectPressureBeforeRage(ctx, actions, candidate, out reason))
                return true;

            if (TryRejectActionBeforeMarkedPreyTool(ctx, actions, candidate, out reason))
                return true;

            if (TryRejectOffElementDamage(ctx, actions, candidate, out reason))
                return true;

            return TryRejectPressureOffPrey(ctx, actions, candidate, out reason);
        }

        private static bool TryRejectOffElementDamage(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (!candidate.IsDamage)
                return false;

            var dominantSpells = BreedElementPriorityRegistry
                .GetDominantElementSpells(ctx)
                .ToArray();
            if (dominantSpells.Length == 0
                || !DominantElementOffensePolicy.IsOffDominantElementDamage(
                    ctx,
                    candidate,
                    dominantSpells))
            {
                return false;
            }

            if (IsRageBuilderCandidate(actions, candidate))
            {
                candidate.AllowOffDominantElement = true;
                return false;
            }

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            var isLethal = targetLife > 0 && candidate.EstimatedDamage >= targetLife;
            if (!ShouldVetoNonLethalOffElement(
                isLethal,
                DominantElementOffensePolicy.HasLegalDamagePlan(ctx, actions, dominantSpells)))
            {
                candidate.AllowOffDominantElement = true;
                return false;
            }

            reason = "ouginak non-lethal off-element damage rejected";
            return true;
        }

        private static bool TryRejectPressureBeforeRage(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null
                || actions == null
                || candidate?.Target == null
                || !candidate.IsDamage
                || !candidate.Target.IsAlive())
            {
                return false;
            }

            var targetHasPrey = actions.HasState(candidate.Target, PreyState);
            var hasRage = ctx.Fighter.HasState(514);
            var hasMarkedPreyTool = HasMarkedPreyTool(actions);
            var candidateIsRageBuilder = IsRageBuilderCandidate(actions, candidate);
            var rageBuilderLegal = HasLegalRageBuilder(ctx, actions, candidate.Target);
            var requiresRageBuilder = ShouldRequireRageBuilder(
                targetHasPrey,
                hasRage,
                hasMarkedPreyTool,
                candidateIsRageBuilder,
                rageBuilderLegal);
            if (!requiresRageBuilder)
            {
                return false;
            }

            reason = "ouginak must build Rage before pressure on the marked prey";
            return true;
        }

        private static bool TryRejectActionBeforePreyMark(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || actions == null || candidate == null)
                return false;

            var hasActivePrey = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && actions.HasState(enemy, PreyState));
            var markProposal = actions.ProposedCandidates
                .Where(proposal => proposal != null
                    && IsPreyMarkSpell(proposal.SpellId)
                    && proposal.IntentSource != null
                    && proposal.IntentSource.IndexOf(
                        "Ouginak:controller",
                        StringComparison.OrdinalIgnoreCase) >= 0
                    && proposal.Target != null
                    && proposal.Target.IsAlive())
                .OrderBy(proposal => proposal.SpellId)
                .FirstOrDefault();
            var markLegal = markProposal != null
                && actions.FindCastPlan(markProposal.SpellId, markProposal.Target) != null;
            var candidateIsControllerMark = IsPreyMarkSpell(candidate.SpellId)
                && candidate.IntentSource != null
                && candidate.IntentSource.IndexOf(
                    "Ouginak:controller",
                    StringComparison.OrdinalIgnoreCase) >= 0;
            if (!ShouldRequirePreyMark(
                hasActivePrey,
                markLegal,
                candidateIsControllerMark))
            {
                return false;
            }

            reason = "ouginak must cast Proie before another action";
            return true;
        }

        private static bool IsPreyMarkSpell(int spellId)
        {
            return spellId == Prey || spellId == Gibier;
        }

        internal static bool ShouldRequirePreyMark(
            bool hasActivePrey,
            bool markLegal,
            bool candidateIsControllerMark)
        {
            return !hasActivePrey && markLegal && !candidateIsControllerMark;
        }

        internal static bool ShouldRequireRageBuilder(
            bool targetHasPrey,
            bool hasRage,
            bool hasMarkedPreyTool,
            bool candidateIsRageBuilder,
            bool rageBuilderLegal)
        {
            return targetHasPrey
                && !hasRage
                && hasMarkedPreyTool
                && !candidateIsRageBuilder
                && rageBuilderLegal;
        }

        private static bool HasMarkedPreyTool(AdventurerActions actions)
        {
            return SelectMarkedPreyTool(actions) > 0;
        }

        private static int SelectMarkedPreyTool(AdventurerActions actions)
        {
            return OuginakAdventurerController.SelectAcharnementSpell(
                actions.GetKnownSpellFacts()
                    .Where(facts => facts != null)
                    .Select(facts => facts.SpellId));
        }

        private static bool TryRejectActionBeforeMarkedPreyTool(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || actions == null || candidate == null)
                return false;

            var toolSpellId = SelectMarkedPreyTool(actions);
            var prey = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && actions.HasState(enemy, PreyState))
                .OrderBy(enemy => enemy.Id)
                .FirstOrDefault();
            var toolPlan = toolSpellId > 0 && prey != null
                ? actions.FindCastPlan(toolSpellId, prey)
                : null;
            var toolLegal = toolPlan != null && toolPlan.MovementCost == 0;
            var candidateIsTool = candidate.SpellId == toolSpellId
                && candidate.Target != null
                && prey != null
                && candidate.Target.Id == prey.Id;
            if (!ShouldRejectActionBeforeMarkedPreyTool(
                prey != null,
                ctx.Fighter.HasState(514),
                toolLegal,
                candidateIsTool))
            {
                return false;
            }

            reason = "ouginak must cast the marked-prey tool before another action";
            return true;
        }

        internal static bool ShouldRejectActionBeforeMarkedPreyTool(
            bool targetHasPrey,
            bool hasRage,
            bool toolLegal,
            bool candidateIsTool)
        {
            return targetHasPrey
                && hasRage
                && toolLegal
                && !candidateIsTool;
        }

        private static bool IsRageBuilderCandidate(
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (actions == null || candidate == null || candidate.SpellId <= 0)
                return false;

            var facts = actions.GetKnownSpellFacts()
                .FirstOrDefault(entry => entry != null && entry.SpellId == candidate.SpellId);
            return OuginakAdventurerController.IsRageGeneratingSpell(facts);
        }

        private static bool HasLegalRageBuilder(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor target)
        {
            if (ctx?.Fighter == null || actions == null || target == null)
                return false;

            return actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null
                    && OuginakAdventurerController.IsRageGeneratingSpell(facts)
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    && facts.Semantic.ApCost <= ctx.Fighter.AP)
                .Any(facts => actions.FindCastPlan(facts.SpellId, target) != null);
        }

        internal static bool ShouldVetoNonLethalOffElement(
            bool isLethal,
            bool dominantLegalThisTurn)
        {
            return !isLethal && dominantLegalThisTurn;
        }

        /// <summary>
        /// The prey mark is the class contract: once an enemy carries it, all
        /// pressure stays on that enemy. Another target may only be hit when
        /// the prey is out of reach for the rest of the turn.
        /// </summary>
        private static bool TryRejectPressureOffPrey(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx == null || candidate == null)
                return false;

            if (!candidate.IsDamage && !candidate.IsControl && !candidate.IsDebuff)
                return false;

            var fighter = ctx.Fighter;
            var target = candidate.Target;
            if (fighter == null
                || target == null
                || !target.IsAlive()
                || !target.IsEnnemyWith(fighter)
                || target.HasState(PreyState))
            {
                return false;
            }

            var prey = FindActivePrey(ctx);
            if (prey == null)
                return false;

            // A cast aimed at another enemy whose zone also covers the prey
            // still pressures the prey: keep it legal.
            if (actions != null
                && candidate.SpellId > 0
                && candidate.CastCell != null
                && actions.WouldDamageHitTarget(candidate.SpellId, prey, candidate.CastCell))
            {
                return false;
            }

            if (!CanStillAttackPreyThisTurn(ctx, actions, prey))
                return false; // prey out of reach for the rest of the turn

            reason = "ouginak prey still reachable; off-prey pressure rejected";
            return true;
        }

        internal static bool ShouldRejectOffPreyPressure(
            bool candidatePressures,
            bool targetsLiveEnemy,
            bool targetHasPreyState,
            bool hasActivePrey,
            bool castCoversPrey,
            bool preyStillReachable)
        {
            if (!candidatePressures)
                return false;
            if (!targetsLiveEnemy || targetHasPreyState)
                return false;
            if (!hasActivePrey || castCoversPrey)
                return false;
            if (!preyStillReachable)
                return false;
            return true;
        }

        private static FightActor FindActivePrey(AdventurerContext ctx)
        {
            var enemies = ctx != null ? ctx.Enemies : null;
            return (enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.HasState(PreyState))
                .OrderBy(enemy => enemy.Id)
                .FirstOrDefault();
        }

        private static bool CanStillAttackPreyThisTurn(
            AdventurerContext ctx,
            AdventurerActions actions,
            FightActor prey)
        {
            var fighter = ctx != null ? ctx.Fighter : null;
            if (fighter == null || prey == null || prey.Cell == null)
                return false;

            var dominantSpells = new HashSet<int>(
                BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            foreach (var spell in fighter.Spells.Values)
            {
                if (spell == null
                    || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost > fighter.AP)
                {
                    continue;
                }

                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!AdventurerActions.IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;

                // Count only spells the policy allows on the prey: a
                // dominant-element hit, or an off-element hit lethal enough to
                // kill the prey.
                if (dominantSpells.Count > 0
                    && DominantElementOffensePolicy.IsOffDominantElementDamage(
                        ctx.DominantElement,
                        dominantSpells,
                        spell.Id,
                        semantic)
                    && !IsLethalOnPrey(ctx, semantic, prey))
                {
                    continue;
                }

                if (actions != null && actions.FindCastPlan(spell.Id, prey) != null)
                    return true;
            }

            return false;
        }

        private static bool IsLethalOnPrey(
            AdventurerContext ctx,
            SpellSemantic semantic,
            FightActor prey)
        {
            var damage = AdventurerDamageEstimator.Estimate(semantic, ctx.Fighter, prey);
            return damage > 0 && prey.LifePoints > 0 && damage >= prey.LifePoints;
        }

        public override bool AllowsFallbackDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            string reason;
            if (!TryRejectPressureOffPrey(ctx, actions, candidate, out reason))
                return true;

            ctx?.Trace?.Info("Ouginak", $"fallback off-prey pressure skipped: {reason}");
            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ScorePreyLock(
                candidate?.Target?.HasState(PreyState) == true,
                candidate != null && (candidate.IsDamage || candidate.IsControl || candidate.IsDebuff));
        }

        internal static double ScorePreyLock(bool targetsPrey, bool isPressure)
        {
            return targetsPrey && isPressure ? PreyLockBonus : 0d;
        }
    }
}

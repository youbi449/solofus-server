using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class SacrieurAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int Mutilation = 12737;
        private const int Berserk = 12743;
        private const int Punition = 12741;

        public SacrieurAdventurerPolicy()
            : base(PlayableBreedEnum.Sacrieur, "Sacrieur lock/protect policy", 2, 4, true, 18d, 8d, 0d)
        {
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return 0d;

            var lifeRatio = LifeRatio(ctx);
            if (candidate.SpellId == Mutilation)
                return lifeRatio <= 0.35d ? -85d : 155d;

            if (candidate.SpellId == Berserk)
                return lifeRatio <= 0.35d ? -110d : lifeRatio <= 0.75d ? 70d : 28d;

            var score = 0d;
            if (candidate.IsDamage)
                score += (1d - lifeRatio) * 42d;

            if (candidate.SpellId == Punition)
            {
                var permanentDamages = PermanentDamages(ctx);
                if (SacrieurTacticalRules.ShouldChainPunition(lifeRatio, permanentDamages))
                    score += 30d + permanentDamages * 0.5d;
            }

            if (candidate.Semantic != null
                && (candidate.Semantic.TotalAverageHeal > 0
                    || candidate.Semantic.HasCapability(SpellCapability.BuffsVitality)
                    || candidate.Semantic.HasCapability(SpellCapability.BuffsResistance)))
            {
                score += lifeRatio <= 0.55d ? 46d : 10d;
            }

            return score;
        }

        public override bool ShouldHoldMeleeContact(AdventurerContext ctx, bool actionSucceeded)
        {
            var hasLivingEnemy = (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive());
            return ShouldHoldMeleeContact(
                actionSucceeded,
                hasLivingEnemy,
                LifeRatio(ctx),
                HasDominantCastGeometryNextTurn(ctx));
        }

        internal static bool ShouldHoldMeleeContact(
            bool actionSucceeded,
            bool hasLivingEnemy,
            double lifeRatio,
            bool hasDominantCastGeometry)
        {
            return actionSucceeded
                && hasLivingEnemy
                && lifeRatio > SacrieurTacticalRules.CriticalLifeRatio
                && hasDominantCastGeometry;
        }

        public override IEnumerable<FightActor> SelectActorTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            if ((spellId == Mutilation
                    || spellId == Berserk
                    || spellId == SacrieurTacticalRules.ChatimentSpellId)
                && ctx?.Fighter != null)
                return new[] { ctx.Fighter };

            return null;
        }

        public override bool AllowsContactTrade(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.SpellId == Punition
                && candidate.IsDamage
                && SacrieurTacticalRules.ShouldChainPunition(LifeRatio(ctx), PermanentDamages(ctx));
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            var lifeRatio = LifeRatio(ctx);
            if (candidate.SpellId == Mutilation || candidate.SpellId == Berserk)
            {
                var hasSelfBuff = HasSelfBuff(ctx, candidate.SpellId);
                if (candidate.SpellId == Mutilation
                    && SacrieurTacticalRules.ShouldRecastMutilationForShield(
                        lifeRatio,
                        hasSelfBuff,
                        SacrieurMechanicAdvisor.HasCoagulationState(ctx)))
                {
                    var missingLife = System.Math.Max(0, ctx.Fighter.MaxLifePoints - ctx.Fighter.LifePoints);
                    var shieldPayoff = 90d + System.Math.Min(160d, missingLife * 0.15d);
                    candidate.IsBuff = false;
                    candidate.IsSetup = true;
                    candidate.FollowUpScore = System.Math.Max(candidate.FollowUpScore, shieldPayoff);
                    candidate.MechanicPayoffEvaluated = true;
                    candidate.MechanicPayoffScore = System.Math.Max(candidate.MechanicPayoffScore, shieldPayoff);
                    candidate.MechanicPayoffReason = "sacrieur mutilation recast converts the live charge into a shield";
                    candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
                }
                else if (RejectSelfDamageBoost(candidate.SpellId, lifeRatio, hasSelfBuff, out reason))
                {
                    return true;
                }

                if (candidate.SpellId == Mutilation
                    && SacrieurMechanicAdvisor.HasVerifiedMutilationOutcome(ctx, candidate))
                {
                    // The live damage bonus is carried by Mutilation's raw
                    // effect chain, which the flattened semantic does not
                    // expose as a generic buff or setup capability.
                    candidate.IsSetup = true;
                    candidate.ContractOutcome = new AdventurerContractOutcome(
                        true,
                        "verified Sacrieur Mutilation self-buff outcome");
                }
            }

            return false;
        }

        private static double LifeRatio(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null || ctx.Fighter.MaxLifePoints <= 0)
                return 1d;

            return System.Math.Max(0d, System.Math.Min(1d, ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints));
        }

        private static int PermanentDamages(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Stats?.Health?.PermanentDamages ?? 0;
        }

        internal static bool RejectSelfDamageBoost(
            int spellId,
            double lifeRatio,
            bool hasSelfBuff,
            out string reason)
        {
            reason = null;
            if (spellId != Mutilation && spellId != Berserk)
                return false;

            if (lifeRatio <= SacrieurTacticalRules.CriticalLifeRatio)
            {
                reason = "sacrieur critical life forbids self-damage setup";
                return true;
            }

            if (hasSelfBuff)
            {
                reason = spellId == Mutilation
                    ? "sacrieur mutilation is already active"
                    : "sacrieur berserk is already active";
                return true;
            }

            return false;
        }

        private static bool HasSelfBuff(AdventurerContext ctx, int spellId)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.GetBuffs(entry => entry != null
                    && entry.Spell != null
                    && entry.Spell.Id == spellId).Any();
        }

        private static bool HasDominantCastGeometryNextTurn(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Fight == null || ctx.Fighter.Cell == null || ctx.Fighter.Team == null)
                return false;

            var actions = new AdventurerActions(ctx);
            var dominantSpells = new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(ctx));
            var maxAp = ctx.Fighter.Stats?.AP?.TotalMax ?? 0;
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Spell == null
                    || facts.Semantic == null
                    || facts.SpellId == Mutilation
                    || !dominantSpells.Contains(facts.SpellId)
                    || facts.Semantic.ApCost > maxAp
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                foreach (var enemy in ctx.Enemies.Where(enemy => enemy?.Cell != null && enemy.IsAlive()))
                {
                    var nextTurnCast = new SpellCastInformations(ctx.Fighter, facts.Spell, enemy.Cell)
                    {
                        CastCell = ctx.Fighter.Cell,
                        BypassedConditions = new[]
                        {
                            SpellCastResult.CANNOT_PLAY,
                            SpellCastResult.UNWALKABLE_CELL,
                            SpellCastResult.NOT_ENOUGH_AP,
                            SpellCastResult.HISTORY_ERROR
                        }
                    };
                    if (ctx.Fighter.CanCastSpell(nextTurnCast) == SpellCastResult.OK
                        && !actions.WouldHitAlly(facts.SpellId, enemy.Cell, ctx.Fighter.Cell))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static FightActor FindCriticalAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null
                    && ctx?.Fighter != null
                    && ally.Id != ctx.Fighter.Id
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0)
                .OrderBy(ally => ally.LifePoints / (double)ally.MaxLifePoints)
                .FirstOrDefault(ally => ally.LifePoints / (double)ally.MaxLifePoints
                    <= SacrieurTacticalRules.CriticalLifeRatio);
        }
    }
}

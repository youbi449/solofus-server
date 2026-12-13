using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public abstract class AdventurerBreedPolicy : IAdventurerBreedPolicy
    {
        protected AdventurerBreedPolicy(
            PlayableBreedEnum breed,
            string movementName,
            int preferredMinDistance,
            int preferredMaxDistance,
            bool allowsEnemyContact,
            double engageWeight,
            double safetyWeight,
            double allySpacingWeight)
        {
            Breed = breed;
            MovementPolicy = AdventurerMovementPolicy.Create(
                breed,
                movementName,
                preferredMinDistance,
                preferredMaxDistance,
                allowsEnemyContact,
                engageWeight,
                safetyWeight,
                allySpacingWeight);
        }

        public PlayableBreedEnum Breed { get; private set; }

        public AdventurerMovementPolicy MovementPolicy { get; private set; }

        public virtual bool AllowsGenericDirectApproach
        {
            get { return true; }
        }

        public virtual bool ShouldHoldMeleeContact(AdventurerContext ctx, bool actionSucceeded)
        {
            return false;
        }

        public virtual bool ShouldForceLeaveEnemyContact(
            AdventurerContext ctx,
            int nearestEnemyDistance,
            int remainingMp)
        {
            return false;
        }

        public virtual bool UsesCellTargeting(int spellId, SpellSemantic semantic)
        {
            return false;
        }

        public virtual IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            return null;
        }

        public virtual IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            return null;
        }

        public virtual bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            return false;
        }

        /// <summary>
        /// Candidate veto with access to the live cast-plan helpers. Policies
        /// that only need context and candidate data keep the 3-argument
        /// override; the default simply forwards to it so the common planner
        /// can always call this richer signature.
        /// </summary>
        public virtual bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            return TryRejectCandidate(ctx, candidate, out reason);
        }

        public virtual bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return false;
        }

        public virtual bool AllowsContactTrade(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return false;
        }

        public virtual bool AllowsFallbackDamageChoice(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            return true;
        }

        public virtual double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return 0d;
        }
    }
}

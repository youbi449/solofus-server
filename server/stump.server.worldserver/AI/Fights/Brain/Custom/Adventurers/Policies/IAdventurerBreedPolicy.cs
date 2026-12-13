using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public interface IAdventurerBreedPolicy
    {
        PlayableBreedEnum Breed { get; }

        AdventurerMovementPolicy MovementPolicy { get; }

        bool AllowsGenericDirectApproach { get; }

        bool ShouldHoldMeleeContact(AdventurerContext ctx, bool actionSucceeded);

        bool ShouldForceLeaveEnemyContact(AdventurerContext ctx, int nearestEnemyDistance, int remainingMp);

        bool UsesCellTargeting(int spellId, SpellSemantic semantic);

        IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic);

        IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic);

        bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason);

        bool AllowsFallbackDamageChoice(AdventurerContext ctx, AdventurerActions actions, AdventurerCandidate candidate);

        bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate);

        bool AllowsContactTrade(AdventurerContext ctx, AdventurerCandidate candidate);

        double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate);
    }

    public interface IAdventurerRankedCandidatePolicy
    {
        IReadOnlyList<AdventurerCandidate> ApplyRankedCandidatePolicy(
            AdventurerContext ctx,
            IEnumerable<AdventurerCandidate> candidates);
    }
}

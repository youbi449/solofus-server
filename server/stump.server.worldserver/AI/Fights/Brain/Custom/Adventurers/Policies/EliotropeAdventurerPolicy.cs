using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class EliotropeAdventurerPolicy : AdventurerBreedPolicy
    {
        internal const int Conjuration = 14614;

        public EliotropeAdventurerPolicy()
            : base(PlayableBreedEnum.Eliotrope, "Eliotrope portal lane policy", 4, 7, false, 10d, 14d, 6d)
        {
        }

        public override IEnumerable<FightActor> SelectActorTargets(
            AdventurerContext ctx,
            int spellId,
            SpellSemantic semantic)
        {
            if (spellId != Conjuration)
                return base.SelectActorTargets(ctx, spellId, semantic);

            // Conjuration is a 2.73 hostile utility: its semantic payload is a
            // triggered damage-taken multiplier, so the generic utility target
            // classifier does not reliably expose enemies. Keep the target in
            // the class policy so the planner can record the real tactical veto
            // below instead of leaving the learned spell invisible.
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive())
                .OrderBy(enemy => enemy.LifePoints)
                .ThenBy(enemy => enemy.Id);
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (candidate?.SpellId != Conjuration)
                return base.TryRejectCandidate(ctx, candidate, out reason);

            var targetsEnemy = candidate.Target != null
                && (ctx?.Enemies ?? Enumerable.Empty<FightActor>()).Contains(candidate.Target);
            if (!targetsEnemy)
            {
                reason = "conjuration requires enemy target";
                return true;
            }

            // The immediate vulnerability only exists when Conjuration is
            // projected through a portal (otherwise it merely waits for the
            // target to traverse one). Generic actor-target planning cannot
            // preserve that projection, so direct candidates are intentionally
            // rejected. A portal advisor candidate can opt in by setting
            // IsPortalRouted and still passes the shared offensive-follow-up
            // rule before ranking.
            if (!candidate.IsPortalRouted)
            {
                reason = "conjuration requires portal-routed cast";
                return true;
            }

            return false;
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate?.SpellId == Conjuration && candidate.IsPortalRouted)
                return 48d;

            return base.ScoreCandidate(ctx, candidate);
        }
    }
}

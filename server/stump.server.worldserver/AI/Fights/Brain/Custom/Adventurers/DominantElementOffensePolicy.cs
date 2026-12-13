using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    internal static class DominantElementOffensePolicy
    {
        public static bool IsOffDominantElementDamage(
            AdventurerElement dominantElement,
            IEnumerable<int> dominantSpellIds,
            int spellId,
            SpellSemantic semantic)
        {
            if (dominantElement == AdventurerElement.Unknown
                || dominantElement == AdventurerElement.Neutral)
            {
                return false;
            }

            // The breed/element registry is the explicit gameplay contract.
            // Some spells can deal two elements (normal/critical or a custom
            // branch), so checking only the first semantic element rejects a
            // valid dominant spell such as Ecaflip's Bluff.
            var dominantSpells = new HashSet<int>(dominantSpellIds ?? Enumerable.Empty<int>());
            if (spellId > 0 && dominantSpells.Contains(spellId))
                return false;

            if (HasBestElementDamage(semantic))
                return false;

            if (semantic != null && semantic.PrimaryElement != null)
            {
                var spellElement = AdventurerElementResolver.FromElementType(semantic.PrimaryElement.Value);
                if (spellElement != AdventurerElement.Unknown
                    && spellElement != AdventurerElement.Neutral)
                {
                    return spellElement != dominantElement;
                }
            }

            return spellId > 0
                && dominantSpells.Count > 0
                && !dominantSpells.Contains(spellId);
        }

        public static bool IsOffDominantElementDamage(
            AdventurerContext context,
            AdventurerCandidate candidate,
            IEnumerable<int> dominantSpellIds)
        {
            if (context == null || candidate == null)
                return false;

            // Keep the explicit breed route authoritative before inspecting
            // all possible normal/critical outcomes of a hybrid spell.
            var dominantSpells = new HashSet<int>(dominantSpellIds ?? Enumerable.Empty<int>());
            if (candidate.SpellId > 0 && dominantSpells.Contains(candidate.SpellId))
                return false;

            if (HasBestElementDamage(candidate.Semantic))
                return false;

            var applicableElements = AdventurerContractOutcomeEvaluator.Instance
                .GetApplicableDamageElements(
                    candidate.Spell,
                    context.Breed,
                    context.Fighter,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell);
            if (applicableElements.Count > 0)
            {
                return HasOffDominantApplicableElement(
                    context.DominantElement,
                    applicableElements);
            }

            return IsOffDominantElementDamage(
                context.DominantElement,
                dominantSpellIds,
                candidate.SpellId,
                candidate.Semantic);
        }

        private static bool HasBestElementDamage(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.Damages.Any(damage => damage != null && damage.IsBestElement);
        }

        internal static bool HasOffDominantApplicableElement(
            AdventurerElement dominantElement,
            IEnumerable<AdventurerElement> applicableElements)
        {
            if (dominantElement == AdventurerElement.Unknown
                || dominantElement == AdventurerElement.Neutral)
            {
                return false;
            }

            return (applicableElements ?? Enumerable.Empty<AdventurerElement>())
                .Any(element => element != AdventurerElement.Unknown
                    && element != AdventurerElement.Neutral
                    && element != dominantElement);
        }

        public static bool AllowsException(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.AllowOffDominantElement
                || candidate.IsPortalRouted
                || candidate.IsHeal
                    && candidate.Priority == AdventurerCandidatePriority.Emergency
                    && context?.Breed != PlayableBreedEnum.Eniripsa)
            {
                return true;
            }

            return (context?.Breed == PlayableBreedEnum.Eliotrope
                    || context?.Breed == PlayableBreedEnum.Roublard)
                && (candidate.IsSetup
                    || candidate.IsSummon
                    || candidate.MechanicPriority == AdventurerCandidatePriority.BombWall);
        }

        /// <summary>
        /// An off-element hit is normally refused.  The only generic escape
        /// hatch is a real emergency: the fighter is in contact with an
        /// enemy, or the current cell is known to be unsafe for the next
        /// enemy turn.  The planner enables this flag only after it has found
        /// no legal dominant-element damage candidate, and the trace names
        /// the exception so it cannot look like a normal rotation.
        /// </summary>
        internal static bool ShouldAllowEmergencyOffElement(
            int nearestEnemyDistance,
            bool currentCellThreatened)
        {
            return nearestEnemyDistance >= 0
                && nearestEnemyDistance <= 1
                || currentCellThreatened;
        }

        internal static int NearestEnemyDistance(AdventurerContext context)
        {
            if (context?.Fighter?.Cell == null)
                return -1;

            var origin = new MapPoint(context.Fighter.Cell);
            return (context.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)origin.ManhattanDistanceTo(new MapPoint(enemy.Cell)))
                .DefaultIfEmpty(-1)
                .Min();
        }

        /// <summary>
        /// True when a listed damage spell still has a legal cast plan this
        /// turn. A missing fighter or actions cannot prove unavailability, so
        /// the caller keeps its off-element veto.
        /// </summary>
        internal static bool HasLegalDamagePlan(
            AdventurerContext ctx,
            AdventurerActions actions,
            IEnumerable<int> spellIds)
        {
            if (ctx?.Fighter == null || actions == null)
                return true;

            var known = false;
            foreach (var spellId in spellIds ?? Enumerable.Empty<int>())
            {
                if (!actions.IsSpellKnown(spellId))
                    continue;

                known = true;
                foreach (var enemy in ctx.Enemies ?? Enumerable.Empty<FightActor>())
                {
                    if (enemy != null
                        && enemy.IsAlive()
                        && actions.CanReachCastCell(spellId, enemy))
                    {
                        return true;
                    }
                }
            }

            return !known;
        }
    }
}

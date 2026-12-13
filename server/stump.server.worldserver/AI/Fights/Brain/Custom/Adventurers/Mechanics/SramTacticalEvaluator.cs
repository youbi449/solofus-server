using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class SramTacticalSnapshot
    {
        public AdventurerElement DominantElement { get; set; }

        public bool HasDominantDirectRoute { get; set; }
    }

    public sealed class SramTacticalProposal
    {
        public bool IsTrap { get; set; }

        public bool IsDirectDamage { get; set; }

        public bool IsLethal { get; set; }

        public AdventurerElement[] DamageElements { get; set; } = new AdventurerElement[0];
    }

    public sealed class SramTacticalEvaluation
    {
        public bool Accepted { get; set; }

        public SramCandidateExposure CandidateExposure { get; set; }

        public string Reason { get; set; }
    }

    public enum SramCandidateExposure
    {
        NormalTargets,
        OneRejectedProbe
    }

    /// <summary>
    /// Pure Sram element rules. Trap elements come from the spell executed by
    /// the trap, never from a second list of trap identifiers.
    /// </summary>
    public static class SramTacticalEvaluator
    {
        public static SramTacticalProposal CreateProposal(
            SpellSemantic semantic,
            bool isLethal = false)
        {
            return CreateProposal(semantic, ResolveTriggeredSpell, isLethal);
        }

        public static SramTacticalProposal CreateProposal(
            SpellSemantic semantic,
            Func<int, int, SpellSemantic> triggeredSpellResolver,
            bool isLethal = false)
        {
            var isTrap = semantic != null
                && semantic.HasCapability(SpellCapability.PlacesTrap);
            var damageElements = isTrap
                ? ResolveTrapDamageElements(semantic, triggeredSpellResolver)
                : ResolveDamageElements(semantic);

            return new SramTacticalProposal
            {
                IsTrap = isTrap,
                IsDirectDamage = !isTrap && damageElements.Length > 0,
                IsLethal = isLethal,
                DamageElements = damageElements
            };
        }

        public static SramTacticalEvaluation Evaluate(
            SramTacticalSnapshot snapshot,
            SramTacticalProposal proposal)
        {
            if (snapshot == null || proposal == null)
                return Reject("sram tactical input missing");

            if (proposal.IsTrap
                && (proposal.DamageElements == null
                    || proposal.DamageElements.Length == 0))
            {
                return Reject(
                    "sram trap payload has no resolved damage element",
                    SramCandidateExposure.OneRejectedProbe);
            }

            if (proposal.IsTrap
                && !ContainsElement(proposal.DamageElements, snapshot.DominantElement))
            {
                return Reject(
                    "sram trap payload is outside dominant element",
                    SramCandidateExposure.OneRejectedProbe);
            }

            if (proposal.IsDirectDamage
                && snapshot.HasDominantDirectRoute
                && !proposal.IsLethal
                && !ContainsElement(proposal.DamageElements, snapshot.DominantElement))
            {
                return Reject("sram non-lethal off-element direct damage rejected");
            }

            return Accept("sram elemental tool accepted");
        }

        public static bool MatchesDominantElement(
            AdventurerElement dominantElement,
            SpellSemantic semantic,
            Func<int, int, SpellSemantic> triggeredSpellResolver)
        {
            var proposal = CreateProposal(semantic, triggeredSpellResolver);
            return ContainsElement(proposal.DamageElements, dominantElement);
        }

        public static bool MatchesDominantElement(
            AdventurerElement dominantElement,
            SpellSemantic semantic)
        {
            return MatchesDominantElement(
                dominantElement,
                semantic,
                ResolveTriggeredSpell);
        }

        private static SpellSemantic ResolveTriggeredSpell(int spellId, int spellLevel)
        {
            try
            {
                return SpellSemanticCache.Get(new Spell(
                    spellId,
                    (short)Math.Max(1, spellLevel)));
            }
            catch
            {
                return null;
            }
        }

        private static AdventurerElement[] ResolveTrapDamageElements(
            SpellSemantic placementSemantic,
            Func<int, int, SpellSemantic> triggeredSpellResolver)
        {
            if (placementSemantic == null || triggeredSpellResolver == null)
                return new AdventurerElement[0];

            return placementSemantic.Specials
                .Where(effect => effect != null
                    && effect.Type == SpecialType.Trap
                    && effect.TriggerSpellId > 0)
                .Select(effect => triggeredSpellResolver(
                    effect.TriggerSpellId,
                    Math.Max(1, effect.TriggerSpellLevel)))
                .Where(triggered => triggered != null)
                .SelectMany(ResolveDamageElements)
                .Distinct()
                .ToArray();
        }

        private static AdventurerElement[] ResolveDamageElements(SpellSemantic semantic)
        {
            if (semantic == null)
                return new AdventurerElement[0];

            return semantic.Damages
                .Where(damage => damage != null)
                .Select(damage => ConvertElement(damage.Element))
                .Where(element => element != AdventurerElement.Unknown)
                .Distinct()
                .ToArray();
        }

        private static AdventurerElement ConvertElement(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return AdventurerElement.Fire;
                case ElementType.Water:
                    return AdventurerElement.Water;
                case ElementType.Earth:
                    return AdventurerElement.Earth;
                case ElementType.Air:
                    return AdventurerElement.Air;
                case ElementType.Neutral:
                    return AdventurerElement.Neutral;
                default:
                    return AdventurerElement.Unknown;
            }
        }

        private static bool ContainsElement(
            IEnumerable<AdventurerElement> elements,
            AdventurerElement expected)
        {
            return elements != null && elements.Contains(expected);
        }

        private static SramTacticalEvaluation Accept(string reason)
        {
            return new SramTacticalEvaluation
            {
                Accepted = true,
                Reason = reason
            };
        }

        private static SramTacticalEvaluation Reject(
            string reason,
            SramCandidateExposure exposure = SramCandidateExposure.NormalTargets)
        {
            return new SramTacticalEvaluation
            {
                Accepted = false,
                CandidateExposure = exposure,
                Reason = reason
            };
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class BreedElementPriorityRegistry
    {
        // Damage spells whose only damage branch is structurally unreachable, so
        // they must never enter a dominant-element route even though their
        // semantic still reports damage of that element.
        //
        // 12791 Ethylo (Pandawa Water): its Effect_DamageWater carries the
        // target mask a,A,*E3531, i.e. the TARGET must already hold Sobre 3531.
        // The only spells that apply that state, Sobre (24037) and Saoul
        // (24036), are mask C - caster only - so the condition can never be
        // satisfied on an enemy. A Water Pandawa that selected Ethylo spent
        // whole fights at zero damage (10 turns, 66 casts, DamageDealt=0), while
        // Vague a Lame (12794) deals real damage because its sub-spell 24024
        // applies the state to the target first.
        private static readonly HashSet<int> s_unreachableDamageSpells = new HashSet<int>
        {
            12791
        };

        private static readonly Dictionary<PlayableBreedEnum, Dictionary<AdventurerElement, int[]>> s_priorities =
            new Dictionary<PlayableBreedEnum, Dictionary<AdventurerElement, int[]>>
            {
                {
                    PlayableBreedEnum.Feca,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 12993, 13014 } },
                        { AdventurerElement.Water, new[] { 12994 } },
                        { AdventurerElement.Earth, new[] { 12983, 13017 } },
                        { AdventurerElement.Air, new[] { 12976, 12989, 13010 } }
                    }
                },
                {
                    PlayableBreedEnum.Iop,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13119, 13147, 13121, 13111, 13144 } },
                        { AdventurerElement.Water, new[] { 13126, 13130, 13133, 13134 } },
                        { AdventurerElement.Earth, new[] { 13123, 13124, 13156, 13125, 13138, 13146, 13106 } },
                        { AdventurerElement.Air, new[] { 13110, 13122, 13139, 13135, 13145, 13131 } }
                    }
                },
                {
                    PlayableBreedEnum.Ouginak,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13755, 13753, 13754 } },
                        { AdventurerElement.Water, new[] { 13799, 13763, 13760, 13762, 13800 } },
                        { AdventurerElement.Earth, new[] { 13756, 13757, 13758, 13794, 13802 } },
                        { AdventurerElement.Air, new[] { 13804, 13796, 13765, 13766, 13789, 13768 } }
                    }
                },
                {
                    PlayableBreedEnum.Cra,
                    new Dictionary<AdventurerElement, int[]>
                    {
                    { AdventurerElement.Fire, new[] { 13086, 13075, 13065, 13082 } },
                    { AdventurerElement.Water, new[] { 13054, 13056, 13063, 13053, 13074, 13062 } },
                    { AdventurerElement.Earth, new[] { 13083, 13078, 13057, 13060, 13062 } },
                    { AdventurerElement.Air, new[] { 13084, 13068, 13082 } }
                    }
                },
                {
                    PlayableBreedEnum.Eniripsa,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 25858, 25857, 25856, 25860, 25862, 25861 } },
                        { AdventurerElement.Water, new[] { 25870, 25872, 25871, 25876, 25873, 25875, 13217 } },
                        { AdventurerElement.Earth, new[] { 25867, 25869, 25865, 25868, 25863, 25864, 25866 } },
                        { AdventurerElement.Air, new[] { 25877, 25878, 25879, 25882, 25880, 25881, 25883 } }
                    }
                },
                {
                    PlayableBreedEnum.Enutrof,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13331, 13368, 13336, 13355, 14273, 13333 } },
                        { AdventurerElement.Water, new[] { 13338, 13363, 13343, 13360, 13345, 13370 } },
                        { AdventurerElement.Earth, new[] { 13352, 13340, 13335, 13330, 13358, 13364 } },
                        { AdventurerElement.Air, new[] { 13353, 13366, 13365, 13372, 14278, 13367 } }
                    }
                },
                {
                    PlayableBreedEnum.Ecaflip,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 12846, 12855, 12870 } },
                        { AdventurerElement.Water, new[] { 12861, 12880, 29785, 12849, 12848, 29680 } },
                        { AdventurerElement.Earth, new[] { 12841, 12859, 12847, 12853, 12866 } },
                        { AdventurerElement.Air, new[] { 12878, 29785, 12851, 12857, 12864, 12882 } }
                    }
                },
                {
                    PlayableBreedEnum.Sadida,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new int[0] },
                        // Base profile only: 13571/13563 are the alternate
                        // variants of 13575/13528, so the Water route was
                        // empty for a companion.
                        { AdventurerElement.Water, new[] { 13575, 13528 } },
                        { AdventurerElement.Earth, new[] { 13516, 13527, 13570 } },
                        { AdventurerElement.Air, new[] { 13575 } }
                    }
                },
                {
                    PlayableBreedEnum.Roublard,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13444, 13433, 13442 } },
                        { AdventurerElement.Water, new[] { 13436, 13449, 13443 } },
                        { AdventurerElement.Earth, new[] { 13491, 13482, 13473 } },
                        { AdventurerElement.Air, new[] { 13435, 13438, 13440 } }
                    }
                },
                {
                    PlayableBreedEnum.Huppermage,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13666, 13718, 13680, 13723, 13681, 13711 } },
                        { AdventurerElement.Water, new[] { 13717, 13667, 13676, 13721, 13677, 13709, 13713 } },
                        { AdventurerElement.Earth, new[] { 13668, 13725, 13674, 13708, 13675, 13715 } },
                        { AdventurerElement.Air, new[] { 13712, 13678, 13726, 13679, 13683, 13672, 13669 } }
                    }
                },
                {
                    PlayableBreedEnum.Eliotrope,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 14588, 14594, 14606, 14608, 14579, 14619 } },
                        { AdventurerElement.Water, new[] { 14618, 14576, 14584, 14593, 14603 } },
                        { AdventurerElement.Earth, new[] { 14581, 14583, 14590, 14605, 14620 } },
                        { AdventurerElement.Air, new[] { 14595, 14575, 14592, 14602 } }
                    }
                },
                {
                    PlayableBreedEnum.Sram,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        // Sournoiserie (12904) and Fourberie (12905) are the two
                        // learnable Fire damage spells; Coupe-gorge (12935) is
                        // the alternate of 12904 and is never learned.
                        { AdventurerElement.Fire, new[] { 12904, 12905 } },
                        { AdventurerElement.Water, new[] { 12937, 12934, 12919, 12922 } },
                        // Attaque Mortelle (12917), Chausse-trappe (12932) and
                        // Perfidie (12949) are alternate-only, and their base
                        // spells do not share their element: 12937 is Water and
                        // 12909 is Air. The learnable Earth damage spells are
                        // Truanderie (12902) and Extorsion (12938).
                        { AdventurerElement.Earth, new[] { 12902, 12938 } },
                        { AdventurerElement.Air, new[] { 12911, 12940, 12909, 12933, 12943 } }
                    }
                },
                {
                    PlayableBreedEnum.Zobal,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13421, 13423 } },
                        { AdventurerElement.Water, new[] { 13396, 13392, 13419, 13422 } },
                        { AdventurerElement.Earth, new[] { 13394, 13389, 13393, 13420 } },
                        { AdventurerElement.Air, new[] { 13405, 13395, 13390, 13415, 13407 } },
                        { AdventurerElement.Neutral, new[] { 13386, 13387, 13388, 13397, 13398, 13399, 13424, 13408, 13400, 13403, 13401, 13402, 13385, 13410 } }
                    }
                },
                {
                    PlayableBreedEnum.Pandawa,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 12796, 12820 } },
                        // Vague a Lame (12794) is the only learnable Pandawa
                        // Water spell whose damage can actually land: its first
                        // damage line is state-gated exactly like Ethylo's, but
                        // it chains sub-spell 24024 (mask a,A) which puts Sobre
                        // on the target first.
                        //
                        // Removed two dead entries:
                        // - 12815 Distillation is the alternate of another pair
                        //   and is never learned by a companion.
                        // - 12791 Ethylo deals Effect_DamageWater only under
                        //   mask a,A,*E3531, i.e. the TARGET must already carry
                        //   Sobre 3531, while the only spells that apply it
                        //   (Sobre 24037 / Saoul 24036) are mask C, caster-only.
                        //   The condition can never be satisfied, so a Water
                        //   Pandawa that picked Ethylo spent whole fights for
                        //   zero damage (10 turns, 66 casts, DamageDealt=0).
                        { AdventurerElement.Water, new[] { 12794 } },
                        { AdventurerElement.Earth, new[] { 12797, 12821, 12790, 12803, 12786 } },
                        { AdventurerElement.Air, new[] { 12782, 12784, 12807, 12809, 12814 } }
                    }
                },
                {
                    PlayableBreedEnum.Steamer,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        // Base profile only: 13826/13867/13835 are the
                        // alternate variants of 13857/13827/13873, so the
                        // Fire route was empty for a companion.
                        { AdventurerElement.Fire, new[] { 13857, 13827, 13873 } },
                        { AdventurerElement.Water, new[] { 13870, 13822, 13825, 13835 } },
                        { AdventurerElement.Earth, new[] { 13821, 13827, 13835 } },
                        { AdventurerElement.Air, new[] { 13861, 13865, 13866, 13835 } }
                    }
                },
                {
                    PlayableBreedEnum.Xelor,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 13257, 13292, 13244, 13261, 13300, 13288 } },
                        { AdventurerElement.Water, new[] { 13242, 13259, 13298, 13256, 13290, 13300, 13283 } },
                        { AdventurerElement.Earth, new[] { 13253, 13299, 13252, 13248, 13281 } },
                        { AdventurerElement.Air, new[] { 13254, 13284, 13245, 13300 } }
                    }
                },
                {
                    PlayableBreedEnum.Osamodas,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 12548, 12551 } },
                        { AdventurerElement.Water, new[] { 12601, 12605, 12615 } },
                        { AdventurerElement.Earth, new[] { 12604, 12614, 12563, 12555 } },
                        { AdventurerElement.Air, new[] { 12600, 12549, 12560 } }
                    }
                },
                {
                    PlayableBreedEnum.Sacrieur,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 12734, 12730, 12749, 12756, 12747, 12750 } },
                        { AdventurerElement.Water, new[] { 12727, 12728, 12745, 12726, 12757, 12755 } },
                        { AdventurerElement.Earth, new[] { 12725, 12731, 12746, 12729, 12732, 12751 } },
                        { AdventurerElement.Air, new[] { 12723, 12748, 12724, 12733, 12752, 12753 } }
                    }
                },
                {
                    PlayableBreedEnum.Forgelance,
                    new Dictionary<AdventurerElement, int[]>
                    {
                        { AdventurerElement.Fire, new[] { 23755, 23754, 23263, 23756, 23753, 23747, 23750 } },
                        { AdventurerElement.Water, new[] { 23393, 23391, 23432, 23392, 23434, 23396, 23268 } },
                        { AdventurerElement.Earth, new[] { 23736, 23731, 23720, 23719, 23726, 23723, 23738 } },
                        { AdventurerElement.Air, new[] { 24219, 23741, 23743, 23734, 23742, 23729, 23735 } }
                    }
                }
            };

        public static double GetBonus(AdventurerContext ctx, int spellId)
        {
            if (ctx == null || spellId <= 0)
                return 0d;

            var priorities = GetDominantElementSpells(ctx).ToArray();
            for (var index = 0; index < priorities.Length; index++)
            {
                if (priorities[index] == spellId)
                    return System.Math.Max(0d, 12d - index * 2d);
            }

            return 0d;
        }

        public static IEnumerable<int> GetOrderedSpells(AdventurerContext ctx)
        {
            if (ctx == null)
                yield break;

            var seen = new HashSet<int>();
            foreach (var spellId in GetDominantElementSpells(ctx))
            {
                if (seen.Add(spellId))
                    yield return spellId;
            }

            Dictionary<AdventurerElement, int[]> byElement;
            if (s_priorities.TryGetValue(ctx.Breed, out byElement) && byElement != null)
            {
                foreach (var priorities in byElement.Values)
                {
                    if (priorities == null)
                        continue;

                    foreach (var spellId in priorities)
                    {
                        if (ctx.Fighter?.GetSpell(spellId)?.CurrentSpellLevel != null
                            && seen.Add(spellId))
                        {
                            yield return spellId;
                        }
                    }
                }
            }

            foreach (var spell in ctx.Fighter?.CompanionSpell
                ?.Where(spell => spell?.CurrentSpellLevel != null)
                .OrderBy(spell => spell.Id)
                ?? Enumerable.Empty<Game.Spells.Spell>())
            {
                if (seen.Add(spell.Id))
                    yield return spell.Id;
            }
        }

        public static IEnumerable<int> GetDominantElementSpells(AdventurerContext ctx)
        {
            if (ctx == null)
                yield break;

            if (ctx.DominantElement == AdventurerElement.Unknown)
                yield break;

            Dictionary<AdventurerElement, int[]> byElement;
            int[] preferred = null;
            if (s_priorities.TryGetValue(ctx.Breed, out byElement) && byElement != null)
                byElement.TryGetValue(ctx.DominantElement, out preferred);

            var dominantSpells = GetBreedDominantElementSpells(ctx, preferred ?? new int[0]);
            foreach (var spellId in dominantSpells)
                yield return spellId;
        }

        private static IEnumerable<int> GetBreedDominantElementSpells(
            AdventurerContext ctx,
            IEnumerable<int> preferred)
        {
            if (ctx.Breed == PlayableBreedEnum.Sram)
                return GetSramDominantElementSpells(ctx, preferred);

            if (ctx.Breed == PlayableBreedEnum.Sadida
                && ctx.DominantElement == AdventurerElement.Air)
            {
                return GetSadidaDominantElementSpells(ctx, preferred);
            }

            return GetSemanticDominantElementSpells(ctx, preferred);
        }

        private static IEnumerable<int> GetSemanticDominantElementSpells(
            AdventurerContext ctx,
            IEnumerable<int> preferred)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.CompanionSpell == null)
                return preferred ?? new int[0];

            var learned = fighter.CompanionSpell
                .Where(spell => spell?.CurrentSpellLevel != null)
                .Select(spell => new
                {
                    Spell = spell,
                    Semantic = SpellSemanticCache.Get(spell)
                })
                .Where(entry => entry.Semantic != null
                    && entry.Semantic.Damages.Any(damage => damage != null
                        && damage.AverageValue > 0
                        && (damage.IsBestElement
                            || AdventurerElementResolver.FromElementType(damage.Element) == ctx.DominantElement)))
                .ToArray();

            // Forgelance has canonical element-route spells whose damage branch
            // is client-only in D2O while server sub-spells perform the real
            // mechanic (Jormun is the Water case). For this breed, preserve
            // learned spells from the explicit 2.73 route instead of dropping
            // them only because semantic damage extraction cannot see that
            // client-only branch.
            var available = ctx.Breed == PlayableBreedEnum.Forgelance
                ? new HashSet<int>(fighter.CompanionSpell
                    .Where(spell => spell?.CurrentSpellLevel != null)
                    .Select(spell => spell.Id))
                : new HashSet<int>(learned.Select(entry => entry.Spell.Id));
            var seen = new HashSet<int>();
            return (preferred ?? new int[0])
                .Where(spellId => !s_unreachableDamageSpells.Contains(spellId))
                .Where(spellId => available.Contains(spellId))
                .Concat(learned
                    .Where(entry => !s_unreachableDamageSpells.Contains(entry.Spell.Id))
                    .OrderByDescending(entry => entry.Semantic.TotalAverageDamage
                        / System.Math.Max(1d, entry.Spell.CurrentSpellLevel.ApCost))
                    .ThenBy(entry => entry.Spell.Id)
                    .Select(entry => entry.Spell.Id))
                .Where(spellId => seen.Add(spellId))
                .ToArray();
        }

        private static IEnumerable<int> GetSadidaDominantElementSpells(
            AdventurerContext ctx,
            IEnumerable<int> preferred)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.CompanionSpell == null)
                return preferred ?? new int[0];

            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = fighter.Level,
                    RequestedElement = ctx.DominantElement,
                    LearnedSpells = fighter.CompanionSpell
                        .Where(spell => spell?.CurrentSpellLevel != null)
                        .Select(SpellSemanticCache.Get)
                        .Where(semantic => semantic != null)
                        .ToArray()
                });

            return SadidaTacticalEvaluator.OrderDominantDamageSpells(
                route,
                preferred);
        }

        private static IEnumerable<int> GetSramDominantElementSpells(
            AdventurerContext ctx,
            IEnumerable<int> preferred)
        {
            var seen = new HashSet<int>();
            var fighter = ctx?.Fighter;
            foreach (var spellId in preferred ?? new int[0])
            {
                var spell = fighter?.GetSpell(spellId);
                if (fighter != null
                    && (spell?.CurrentSpellLevel == null
                        || !SramTacticalEvaluator.MatchesDominantElement(
                            ctx.DominantElement,
                            SpellSemanticCache.Get(spell))))
                {
                    continue;
                }

                if (seen.Add(spellId))
                    yield return spellId;
            }

            if (fighter?.CompanionSpell == null)
                yield break;

            foreach (var spell in fighter.CompanionSpell
                .Where(spell => spell?.CurrentSpellLevel != null)
                .OrderBy(spell => spell.Id))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (SramTacticalEvaluator.MatchesDominantElement(
                        ctx.DominantElement,
                        semantic)
                    && seen.Add(spell.Id))
                {
                    yield return spell.Id;
                }
            }
        }
    }
}

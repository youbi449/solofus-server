using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement
{
    public readonly struct PrepSpellPlacementProfile
    {
        public PrepSpellPlacementProfile(
            AdventurerPrepRole role,
            int preferredMinRange,
            int preferredMaxRange,
            int maxOffensiveRange)
        {
            Role = role;
            PreferredMinRange = preferredMinRange;
            PreferredMaxRange = preferredMaxRange;
            MaxOffensiveRange = maxOffensiveRange;
        }

        public AdventurerPrepRole Role { get; }
        public int PreferredMinRange { get; }
        public int PreferredMaxRange { get; }
        public int MaxOffensiveRange { get; }
    }

    public static class AdventurerPrepRoleResolver
    {
        public static AdventurerPrepRole FromCombatRole(AdventurerCombatRole role)
        {
            switch (role)
            {
                case AdventurerCombatRole.MeleeBruiser:
                    return AdventurerPrepRole.Melee;
                case AdventurerCombatRole.Tank:
                    return AdventurerPrepRole.BodySupport;
                case AdventurerCombatRole.Support:
                case AdventurerCombatRole.Healer:
                    return AdventurerPrepRole.BodySupport;
                case AdventurerCombatRole.RangedDamage:
                case AdventurerCombatRole.DamageDealer:
                    return AdventurerPrepRole.Ranged;
                case AdventurerCombatRole.Controller:
                case AdventurerCombatRole.Summoner:
                    return AdventurerPrepRole.RangedSupport;
                default:
                    return AdventurerPrepRole.Ranged;
            }
        }

        public static void GetPreferredBand(AdventurerPrepRole role, out int min, out int max)
        {
            switch (role)
            {
                case AdventurerPrepRole.Melee:
                    min = 1;
                    max = 3;
                    break;
                case AdventurerPrepRole.BodySupport:
                    min = 1;
                    max = 4;
                    break;
                case AdventurerPrepRole.Ranged:
                    min = 5;
                    max = 10;
                    break;
                default:
                    min = 4;
                    max = 8;
                    break;
            }
        }

        public static PrepSpellPlacementProfile ForCompanion(CompanionActor companion)
        {
            if (companion == null)
                throw new ArgumentNullException(nameof(companion));

            return InferPlacementProfile(companion.Spells?.Values, null, companion.Breed);
        }

        public static PrepSpellPlacementProfile InferPlayerProfile(
            PlayableBreedEnum breed,
            IEnumerable<Spell> spells,
            StatsFields stats)
        {
            return InferPlacementProfile(spells, stats, breed);
        }

        /// <summary>
        /// Dominant offensive spell ranges first; heal short-range → body support;
        /// stats may correct a weak/ambiguous spell signal; breed only as empty fallback.
        /// </summary>
        public static PrepSpellPlacementProfile InferPlacementProfile(
            IEnumerable<Spell> spells,
            StatsFields stats,
            PlayableBreedEnum breedFallback)
        {
            var levels = (spells ?? Enumerable.Empty<Spell>())
                .Select(s => s?.CurrentSpellLevel)
                .Where(level => level != null);
            return InferPlacementProfileFromLevels(levels, stats, breedFallback);
        }

        public static PrepSpellPlacementProfile InferPlacementProfileFromLevels(
            IEnumerable<SpellLevelTemplate> levels,
            StatsFields stats,
            PlayableBreedEnum breedFallback)
        {
            var levelList = (levels ?? Enumerable.Empty<SpellLevelTemplate>()).Where(l => l != null).ToList();
            var offensiveRanges = CollectOffensiveRangesFromLevels(levelList);
            var hasHeal = levelList.Any(HasHealEffect);

            if (offensiveRanges.Count == 0)
            {
                var fallbackRole = hasHeal
                    ? AdventurerPrepRole.BodySupport
                    : FromBreed(breedFallback);
                fallbackRole = ApplyStatsCorrection(fallbackRole, stats, weakSpellSignal: true);
                GetPreferredBand(fallbackRole, out var fbMin, out var fbMax);
                return new PrepSpellPlacementProfile(fallbackRole, fbMin, fbMax, 1);
            }

            var sorted = offensiveRanges.OrderBy(r => r).ToList();
            var median = sorted[sorted.Count / 2];
            var p25 = sorted[sorted.Count / 4];
            var p75 = sorted[Math.Min(sorted.Count - 1, (sorted.Count * 3) / 4)];
            var min = Math.Max(1, p25);
            var max = Math.Max(min + 1, p75);
            var maxOffensive = sorted[sorted.Count - 1];

            var role = ResolveRoleFromSpellSignal(median, hasHeal);
            role = ApplyStatsCorrection(role, stats, weakSpellSignal: IsAmbiguousMedian(median));
            return new PrepSpellPlacementProfile(role, min, max, maxOffensive);
        }

        public static IReadOnlyList<int> CollectOffensiveRangesFromLevels(IEnumerable<SpellLevelTemplate> levels)
        {
            var ranges = new List<int>();
            foreach (var level in levels ?? Enumerable.Empty<SpellLevelTemplate>())
            {
                if (level == null || !HasDamageEffect(level))
                    continue;
                var range = (int)level.Range;
                ranges.Add(range <= 0 ? 1 : range);
            }
            return ranges;
        }

        public static AdventurerPrepRole FromBreed(PlayableBreedEnum breed)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Iop:
                case PlayableBreedEnum.Sacrieur:
                case PlayableBreedEnum.Pandawa:
                case PlayableBreedEnum.Ouginak:
                    return AdventurerPrepRole.Melee;
                case PlayableBreedEnum.Feca:
                case PlayableBreedEnum.Eniripsa:
                    return AdventurerPrepRole.BodySupport;
                case PlayableBreedEnum.Cra:
                case PlayableBreedEnum.Roublard:
                case PlayableBreedEnum.Steamer:
                case PlayableBreedEnum.Sram:
                case PlayableBreedEnum.Ecaflip:
                    return AdventurerPrepRole.Ranged;
                case PlayableBreedEnum.Osamodas:
                case PlayableBreedEnum.Sadida:
                case PlayableBreedEnum.Enutrof:
                case PlayableBreedEnum.Xelor:
                case PlayableBreedEnum.Zobal:
                case PlayableBreedEnum.Eliotrope:
                case PlayableBreedEnum.Huppermage:
                    return AdventurerPrepRole.RangedSupport;
                default:
                    return AdventurerPrepRole.RangedSupport;
            }
        }

        public static AdventurerCombatRole CombatRoleFromBreed(PlayableBreedEnum breed)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Iop:
                case PlayableBreedEnum.Pandawa:
                case PlayableBreedEnum.Ouginak:
                    return AdventurerCombatRole.MeleeBruiser;
                case PlayableBreedEnum.Sacrieur:
                    return AdventurerCombatRole.Tank;
                case PlayableBreedEnum.Feca:
                case PlayableBreedEnum.Eniripsa:
                    return AdventurerCombatRole.Support;
                case PlayableBreedEnum.Cra:
                case PlayableBreedEnum.Roublard:
                case PlayableBreedEnum.Steamer:
                case PlayableBreedEnum.Sram:
                case PlayableBreedEnum.Ecaflip:
                    return AdventurerCombatRole.RangedDamage;
                case PlayableBreedEnum.Osamodas:
                case PlayableBreedEnum.Sadida:
                    return AdventurerCombatRole.Summoner;
                default:
                    return AdventurerCombatRole.Controller;
            }
        }

        private static AdventurerPrepRole ResolveRoleFromSpellSignal(int median, bool hasHeal)
        {
            if (hasHeal && median <= 4)
                return AdventurerPrepRole.BodySupport;
            if (median <= 3)
                return AdventurerPrepRole.Melee;
            if (median <= 6)
                return AdventurerPrepRole.Ranged;
            return AdventurerPrepRole.RangedSupport;
        }

        private static bool IsAmbiguousMedian(int median) => median >= 3 && median <= 5;

        private static AdventurerPrepRole ApplyStatsCorrection(
            AdventurerPrepRole spellRole,
            StatsFields stats,
            bool weakSpellSignal)
        {
            if (stats == null || !weakSpellSignal)
                return spellRole;

            var strength = stats[PlayerFields.Strength].TotalSafe;
            var agility = stats[PlayerFields.Agility].TotalSafe;
            var chance = stats[PlayerFields.Chance].TotalSafe;
            var intelligence = stats[PlayerFields.Intelligence].TotalSafe;
            var best = Math.Max(Math.Max(strength, agility), Math.Max(chance, intelligence));

            AdventurerPrepRole? fromStats = null;
            if (best == strength && strength > agility + 50)
                fromStats = AdventurerPrepRole.Melee;
            else if (best == agility || best == chance || best == intelligence)
                fromStats = AdventurerPrepRole.Ranged;

            if (!fromStats.HasValue)
                return spellRole;
            if (fromStats.Value == AdventurerPrepRole.Melee &&
                (spellRole == AdventurerPrepRole.Ranged || spellRole == AdventurerPrepRole.RangedSupport))
                return AdventurerPrepRole.Melee;
            if (fromStats.Value == AdventurerPrepRole.Ranged && spellRole == AdventurerPrepRole.Melee)
                return AdventurerPrepRole.Ranged;
            return spellRole;
        }

        private static bool HasDamageEffect(SpellLevelTemplate level)
        {
            return EnumerateEffects(level).Any(effect =>
            {
                var category = EffectCategoryMapper.GetCategory(effect.EffectId);
                return EffectCategoryMapper.IsDamage(category);
            });
        }

        private static bool HasHealEffect(SpellLevelTemplate level)
        {
            return EnumerateEffects(level).Any(effect =>
            {
                var category = EffectCategoryMapper.GetCategory(effect.EffectId);
                return EffectCategoryMapper.IsHeal(category);
            });
        }

        private static IEnumerable<EffectDice> EnumerateEffects(SpellLevelTemplate level)
        {
            if (level?.Effects != null)
            {
                foreach (var effect in level.Effects)
                {
                    if (effect != null)
                        yield return effect;
                }
            }

            if (level?.CriticalEffects != null)
            {
                foreach (var effect in level.CriticalEffects)
                {
                    if (effect != null)
                        yield return effect;
                }
            }
        }
    }
}

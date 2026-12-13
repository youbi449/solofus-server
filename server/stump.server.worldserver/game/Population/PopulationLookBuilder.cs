using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Stump.Core.Mathematics;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Breeds;
using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Generates random character appearances for population AI entities.
    /// </summary>
    public static class PopulationLookBuilder
    {
        private static readonly Random s_random = new Random();

        // Each row is a complete outfit: skin, hair, primary, secondary, detail.
        // Keep colors grouped so a character has a coherent palette instead of five
        // unrelated random colors.
        private static readonly int[][] s_colorPalettes =
        {
            // Warm gold, based on Barbofus colors.
            new[] { 0xDA9566, 0x363341, 0xEBB236, 0x795929, 0xC3B3A4 },
            new[] { 0xC9875E, 0x4A3542, 0xD8942C, 0x6D4935, 0xE1C7A4 },
            new[] { 0xE8B78F, 0x563B30, 0xC77937, 0x8D5B3C, 0xF0D3B3 },

            // Cold red, also based on Barbofus colors.
            new[] { 0xE5E4C2, 0x434E58, 0xC1100F, 0xA38051, 0xEADEC0 },
            new[] { 0xC3B3A4, 0x434E58, 0x8F2730, 0x6D7780, 0xE5E4C2 },
            new[] { 0xDA9566, 0x363341, 0x434E58, 0xA38051, 0xEADEC0 }
        };

        private static readonly ElementType[] s_preferredElements =
        {
            ElementType.Fire,
            ElementType.Water,
            ElementType.Earth,
            ElementType.Air,
        };

        /// <summary>
        /// Builds a random character look for the given breed and sex.
        /// </summary>
        public static ActorLook BuildRandomLook(Breed breed, SexTypeEnum sex)
        {
            var look = breed.GetLook(sex, true);

            // Add a random head matching breed + sex
            ApplyRandomHead(look, breed, sex);

            // Apply random colors
            ApplyRandomColors(look);

            return look;
        }

        /// <summary>
        /// Builds a decorative player look with the visual skins of a real
        /// adventurer equipment selection. No inventory is created.
        /// </summary>
        public static ActorLook BuildRandomLook(Breed breed, SexTypeEnum sex, int level, ElementType preferredElement)
        {
            var look = BuildRandomLook(breed, sex);
            ApplyEquipmentSkins(look, level, preferredElement);
            return look;
        }

        /// <summary>
        /// Picks a random breed from available breeds.
        /// </summary>
        public static Breed GetRandomBreed()
        {
            var breedIds = BreedManager.AvailableBreeds;
            var breedEnum = breedIds[s_random.Next(breedIds.Count)];
            return BreedManager.Instance.GetBreed(breedEnum);
        }

        /// <summary>
        /// Returns a random sex.
        /// </summary>
        public static SexTypeEnum GetRandomSex()
        {
            return s_random.Next(2) == 0 ? SexTypeEnum.SEX_MALE : SexTypeEnum.SEX_FEMALE;
        }

        /// <summary>
        /// Returns a random level within the given range.
        /// </summary>
        public static ushort GetRandomLevel(int min, int max)
        {
            var normalizedMin = Math.Max(1, Math.Min(200, min));
            var normalizedMax = Math.Max(normalizedMin, Math.Min(200, max));
            return (ushort)s_random.Next(normalizedMin, normalizedMax + 1);
        }

        /// <summary>
        /// Keeps a population character close to the level of its map subarea.
        /// If the map has no usable level, the configured global range is used.
        /// </summary>
        public static ushort GetRandomLevelForSubArea(int subAreaLevel, int min, int max)
        {
            if (subAreaLevel <= 0)
                return GetRandomLevel(min, max);

            const int levelGap = 8;
            var localMin = Math.Max(min, subAreaLevel - levelGap);
            var localMax = Math.Min(max, subAreaLevel + levelGap);

            return localMin <= localMax
                ? GetRandomLevel(localMin, localMax)
                : GetRandomLevel(min, max);
        }

        public static ushort GetRandomLevelForSubArea(uint subAreaLevel, int min, int max)
        {
            return GetRandomLevelForSubArea(
                subAreaLevel > int.MaxValue ? int.MaxValue : (int)subAreaLevel,
                min,
                max);
        }

        /// <summary>
        /// Chooses the equipment element kept as part of the population identity.
        /// </summary>
        public static ElementType GetRandomPreferredElement()
        {
            return s_preferredElements[s_random.Next(s_preferredElements.Length)];
        }

        public static int PaletteCount => s_colorPalettes.Length;

        public static int RollPaletteIndex()
        {
            return s_random.Next(s_colorPalettes.Length);
        }

        public static int RollHeadIndex(Breed breed, SexTypeEnum sex)
        {
            uint genderValue = sex == SexTypeEnum.SEX_FEMALE ? 1u : 0u;
            var matchingHeads = BreedManager.Instance.Heads.Values
                .Where(h => h.Breed == breed.Id && h.Gender == genderValue)
                .Count();

            return matchingHeads <= 0 ? 0 : s_random.Next(matchingHeads);
        }

        public static ActorLook BuildLookFromRecipe(
            sbyte breedId,
            SexTypeEnum sex,
            int level,
            ElementType preferredElement,
            int paletteIndex,
            int headSkinIndex)
        {
            var breed = BreedManager.Instance.GetBreed((PlayableBreedEnum)breedId);
            if (breed == null)
                return null;

            var look = breed.GetLook(sex, true);
            ApplyHeadByIndex(look, breed, sex, headSkinIndex);
            ApplyPaletteByIndex(look, paletteIndex);
            ApplyEquipmentSkins(look, level, preferredElement);
            return look;
        }

        private static void ApplyHeadByIndex(ActorLook look, Breed breed, SexTypeEnum sex, int headIndex)
        {
            uint genderValue = sex == SexTypeEnum.SEX_FEMALE ? 1u : 0u;

            var matchingHeads = BreedManager.Instance.Heads.Values
                .Where(h => h.Breed == breed.Id && h.Gender == genderValue)
                .ToList();

            if (matchingHeads.Count == 0)
                return;

            var normalizedIndex = Math.Max(0, headIndex) % matchingHeads.Count;
            var head = matchingHeads[normalizedIndex];

            foreach (var skin in head.Skins)
                look.AddSkin(skin);
        }

        private static void ApplyPaletteByIndex(ActorLook look, int paletteIndex)
        {
            var normalizedIndex = Math.Max(0, paletteIndex) % s_colorPalettes.Length;
            var palette = s_colorPalettes[normalizedIndex];
            var newColors = new Dictionary<int, Color>();
            for (int i = 0; i < palette.Length; i++)
                newColors[i + 1] = Color.FromArgb(palette[i]);

            look.SetColors(newColors);
        }

        private static void ApplyRandomHead(ActorLook look, Breed breed, SexTypeEnum sex)
        {
            uint genderValue = sex == SexTypeEnum.SEX_FEMALE ? 1u : 0u;

            var matchingHeads = BreedManager.Instance.Heads.Values
                .Where(h => h.Breed == breed.Id && h.Gender == genderValue)
                .ToList();

            if (matchingHeads.Count == 0)
                return;

            var head = matchingHeads[s_random.Next(matchingHeads.Count)];

            foreach (var skin in head.Skins)
            {
                look.AddSkin(skin);
            }
        }

        private static void ApplyRandomColors(ActorLook look)
        {
            var palette = s_colorPalettes[s_random.Next(s_colorPalettes.Length)];
            var newColors = new Dictionary<int, Color>();
            for (int i = 0; i < palette.Length; i++)
            {
                newColors[i + 1] = Color.FromArgb(palette[i]);
            }

            look.SetColors(newColors);
        }

        private static void ApplyEquipmentSkins(ActorLook look, int level, ElementType preferredElement)
        {
            if (look == null)
                return;

            var equipment = AdventurerEquipmentSelector.Select(level, preferredElement);
            foreach (var appearanceId in equipment.Values
                .Select(item => item.AppearanceId)
                .Where(appearanceId => appearanceId > 0 && appearanceId <= short.MaxValue)
                .Distinct())
            {
                look.AddSkin((short)appearanceId);
            }
        }
    }
}

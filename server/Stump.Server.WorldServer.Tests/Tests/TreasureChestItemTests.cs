using System.Linq;
using System.Collections.Generic;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Items.Player.Custom;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class TreasureChestItemTests
    {
        [Theory]
        [InlineData(31701, 0.01)]
        [InlineData(31702, 0.15)]
        [InlineData(31703, 0.50)]
        [InlineData(31704, 0.0)]
        public void GetEquipmentDropRate_UsesConfiguredTierChance(int treasureId, double expected)
        {
            Assert.Equal(expected, TreasureChestItem.GetEquipmentDropRate(treasureId));
        }

        [Fact]
        public void GetEquipmentDropRate_ScalesUpToRadieuxWhileLegendaryUsesGuaranteedPath()
        {
            var poussiereux = TreasureChestItem.GetEquipmentDropRate(31701);
            var modeste = TreasureChestItem.GetEquipmentDropRate(31702);
            var radieux = TreasureChestItem.GetEquipmentDropRate(31703);
            var legendaire = TreasureChestItem.GetEquipmentDropRate(31704);

            Assert.True(poussiereux > 0);
            Assert.True(modeste > poussiereux);
            Assert.True(radieux > modeste);
            // Legendaire n'utilise pas ce taux : il a 1 equipement garanti + 25% bonus
            Assert.Equal(0.0, legendaire);
        }

        [Theory]
        [InlineData(31701, 0)]
        [InlineData(31702, 0)]
        [InlineData(31703, 0)]
        [InlineData(31704, 1)]
        public void GetGuaranteedEquipmentCount_OnlyLegendaryGuaranteesOneItem(int treasureId, int expected)
        {
            Assert.Equal(expected, TreasureChestItem.GetGuaranteedEquipmentCount(treasureId));
        }

        [Theory]
        [InlineData(31701, 0.0)]
        [InlineData(31702, 0.0)]
        [InlineData(31703, 0.0)]
        [InlineData(31704, 0.25)]
        public void GetExtraEquipmentChance_OnlyLegendaryHasTwentyFivePercentBonus(int treasureId, double expected)
        {
            Assert.Equal(expected, TreasureChestItem.GetExtraEquipmentChance(treasureId));
        }

        [Theory]
        [InlineData(31701, 0.0)]
        [InlineData(31702, 0.0)]
        [InlineData(31703, 0.0)]
        [InlineData(31704, 0.005)]
        public void GetDofusDropRate_OnlyLegendaryCanRollDofus(int treasureId, double expected)
        {
            Assert.Equal(expected, TreasureChestItem.GetDofusDropRate(treasureId));
        }

        [Theory]
        [InlineData(23, true)]
        [InlineData(151, false)]
        [InlineData(35, false)]
        [InlineData(9, false)]
        public void IsDofusType_OnlyMatchesDofusItemType(uint typeId, bool expected)
        {
            Assert.Equal(expected, TreasureChestItem.IsDofusType(typeId));
        }

        [Theory]
        [InlineData(89, true)]    // Cadeau
        [InlineData(164, true)]   // Vêtement
        [InlineData(177, true)]   // Objet d'apparat
        [InlineData(199, true)]   // Costume
        [InlineData(18, false)]   // Familier: a des stats, pas un cosmétique
        [InlineData(16, false)]   // Chapeau: équipement normal
        [InlineData(17, false)]   // Cape: équipement normal
        [InlineData(9, false)]    // Anneau
        [InlineData(15, false)]   // Ressources diverses
        [InlineData(23, false)]   // Dofus
        public void IsCosmeticTypeId_OnlyMatchesPureVanityTypes(uint typeId, bool expected)
        {
            Assert.Equal(expected, TreasureChestItem.IsCosmeticTypeId(typeId));
        }

        [Theory]
        [InlineData(31701, 0.05)]
        [InlineData(31702, 0.05)]
        [InlineData(31703, 0.05)]
        [InlineData(31704, 0.05)]
        public void GetCosmeticDropChance_IsFivePercentForEveryTier(int treasureId, double expected)
        {
            Assert.Equal(expected, TreasureChestItem.GetCosmeticDropChance(treasureId));
        }

        [Fact]
        public void GetEquipmentRaritySearchOrder_ModesteCanFallbackToRadieuxEquipment()
        {
            var order = TreasureChestItem.GetEquipmentRaritySearchOrder(31702).ToArray();

            Assert.Equal(new[] { "RARE", "EPIC", "LEGENDARY" }, order);
        }

        [Fact]
        public void GetEquipmentRaritySearchOrder_PoussiereuxCanFallbackThroughHigherTiers()
        {
            var order = TreasureChestItem.GetEquipmentRaritySearchOrder(31701).ToArray();

            Assert.Equal(new[] { "COMMON", "RARE", "EPIC", "LEGENDARY" }, order);
        }

        [Fact]
        public void IncludeGatherableResourceEntries_AddsGatherResourcesFromEveryZoneJob()
        {
            var lootEntries = new List<BountyLootEntry>
            {
                new BountyLootEntry { ItemId = 5001, MinQuantity = 1, MaxQuantity = 2, DropRate = 0.1f }
            };
            var gatherTargets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2, 1),
                new BountyZoneItemsResolver.HarvestableItemTarget(2001, 24, 40),
                new BountyZoneItemsResolver.HarvestableItemTarget(3001, 26, 140)
            };

            var result = TreasureChestItem.IncludeGatherableResourceEntries(lootEntries, gatherTargets);

            Assert.Contains(result, entry => entry.ItemId == 1001);
            Assert.Contains(result, entry => entry.ItemId == 2001);
            Assert.Contains(result, entry => entry.ItemId == 3001);
        }

        [Fact]
        public void IncludeGatherableResourceEntries_DeduplicatesExistingLootAndKeepsLargestQuantity()
        {
            var lootEntries = new List<BountyLootEntry>
            {
                new BountyLootEntry { ItemId = 1001, MinQuantity = 2, MaxQuantity = 8, DropRate = 0.2f }
            };
            var gatherTargets = new[]
            {
                new BountyZoneItemsResolver.HarvestableItemTarget(1001, 2, 1)
            };

            var result = TreasureChestItem.IncludeGatherableResourceEntries(lootEntries, gatherTargets);
            var merged = Assert.Single(result.Where(entry => entry.ItemId == 1001));

            Assert.Equal(8, merged.MaxQuantity);
            Assert.Equal(0.35f, merged.DropRate);
        }

        [Fact]
        public void BuildEquipmentEntriesFromTemplates_FallsBackToServerEquipmentTemplates()
        {
            var templates = new[]
            {
                new ItemTemplate { Id = 1001, TypeId = 10, Level = 50 },
                new ItemTemplate { Id = 1002, TypeId = 48, Level = 50 },
                new ItemTemplate { Id = 31704, TypeId = 90, Level = 1 }
            };

            var entries = TreasureChestItem.BuildEquipmentEntriesFromTemplates(templates, 50, 31704);

            var entry = Assert.Single(entries);
            Assert.Equal(1001, entry.ItemId);
            Assert.Equal(1, entry.MinQuantity);
            Assert.Equal(1, entry.MaxQuantity);
        }
    }
}

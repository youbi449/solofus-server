using System;
using System.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyPvpRewardTests
    {
        [Fact]
        public void EveryWarRewardSurvivesClientInventoryFiltering()
        {
            var manager = new Stump.Server.WorldServer.Game.Items.ItemManager();
            var ids = (System.Collections.Generic.HashSet<int>)typeof(Stump.Server.WorldServer.Game.Items.ItemManager)
                .GetField("m_client273ItemIds", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(manager);
            ids.Add(666); // Simulate a 2.73 catalog that does not contain legacy war rewards.
            foreach (BountyRarity rarity in Enum.GetValues(typeof(BountyRarity)))
                for (var i = 0; i < 100; i++)
                    Assert.True(manager.IsClient273Item(BountyPvpTargetManager.ResolveGaletReward(rarity, i / 100d, 0).ItemId));
            Assert.True(manager.IsClient273Item((int)ItemIdEnum.ORDRE_DEXECUTION_10085));
            Assert.False(manager.IsClient273Item(999999));
        }

        [Fact]
        public void ResolvePvpExperienceReward_UsesKolizeumOneVsOneFormula()
        {
            var reward = BountyPvpTargetManager.ResolvePvpExperienceReward(
                level: 150,
                lowerBoundExperience: 534476000,
                upperBoundExperience: 550933000);

            Assert.Equal(1645700, reward);
        }

        [Fact]
        public void SeekItemDropChance_IsTwentyPercent()
        {
            Assert.Equal(0.20d, BountyPvpTargetManager.SeekItemDropChance);
        }

        [Theory]
        [InlineData(0.19, true)]
        [InlineData(0.20, false)]
        public void ResolvePvpReward_UsesTwentyPercentSeekItemRoll(double roll, bool expectedDrop)
        {
            var reward = BountyPvpTargetManager.ResolvePvpReward(
                BountyRarity.Rare,
                zoneLevel: 20,
                level: 150,
                lowerBoundExperience: 534476000,
                upperBoundExperience: 550933000,
                seekItemRoll: roll,
                kamasRoll: 0.5d,
                galetRoll: 0.0d,
                galetQuantityRoll: 0.0d);

            Assert.Equal(180, reward.Honor);
            Assert.Equal(5000, reward.Kamas);
            Assert.Equal(1645700, reward.Experience);
            Assert.Equal((int)ItemIdEnum.GALET_BOUCANE_13061, reward.GaletReward.ItemId);
            Assert.Equal(2, reward.GaletReward.Quantity);
            Assert.Equal(expectedDrop, reward.DropSeekItem);
        }

        [Theory]
        [InlineData(BountyRarity.Common, 0.0, 900)]
        [InlineData(BountyRarity.Common, 0.999999, 1100)]
        [InlineData(BountyRarity.Rare, 0.0, 4500)]
        [InlineData(BountyRarity.Rare, 0.999999, 5500)]
        [InlineData(BountyRarity.Epic, 0.0, 13500)]
        [InlineData(BountyRarity.Epic, 0.999999, 16500)]
        [InlineData(BountyRarity.Legendary, 0.0, 27000)]
        [InlineData(BountyRarity.Legendary, 0.999999, 33000)]
        public void ResolveKamasReward_UsesSmallRandomRange(BountyRarity rarity, double roll, int expected)
        {
            Assert.Equal(expected, BountyPvpTargetManager.ResolveKamasReward(rarity, roll));
        }

        [Theory]
        [InlineData(BountyRarity.Common, 0.0, 0.0, (int)ItemIdEnum.GALET_BISTRE_13060, 1)]
        [InlineData(BountyRarity.Common, 0.999999, 0.999999, (int)ItemIdEnum.GALET_ACAJOU_13062, 1)]
        [InlineData(BountyRarity.Rare, 0.50, 0.999999, (int)ItemIdEnum.GALET_ACAJOU_13062, 3)]
        [InlineData(BountyRarity.Epic, 0.80, 0.0, (int)ItemIdEnum.GALET_BRASILLANT_12740, 1)]
        [InlineData(BountyRarity.Legendary, 0.85, 0.999999, (int)ItemIdEnum.GALET_LUNAIRE_13366, 3)]
        [InlineData(BountyRarity.Legendary, 0.999999, 0.0, (int)ItemIdEnum.GALET_SOLAIRE_13367, 1)]
        public void ResolveGaletReward_UsesRandomGaletTable(
            BountyRarity rarity,
            double galetRoll,
            double quantityRoll,
            int expectedItemId,
            int expectedQuantity)
        {
            var reward = BountyPvpTargetManager.ResolveGaletReward(rarity, galetRoll, quantityRoll);

            Assert.Equal(expectedItemId, reward.ItemId);
            Assert.Equal(expectedQuantity, reward.Quantity);
        }

        [Fact]
        public void BountyPvpRewards_AreInjectedIntoFightResultInsteadOfChat()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");
            var fight = ReadRepositoryFile("server/stump.server.worldserver/game/fights/Agression/FightBountyPvpAgression.cs");
            var handler = ReadRepositoryFile("server/stump.server.worldserver/Handlers/Context/ContextFightHandler.cs");

            Assert.Contains("BountyPvpTargetManager.ApplyWinnerFightResult(winnerResult, slot);", fight);
            Assert.Contains("result.Loot.Kamas += reward.Kamas;", manager);
            Assert.Contains("result.AddEarnedExperience(reward.Experience);", manager);
            Assert.Contains("result.Loot.AddItem(reward.GaletReward.ItemId, (uint)reward.GaletReward.Quantity);", manager);
            Assert.Contains("result.Loot.AddItem((int)ItemIdEnum.ORDRE_DEXECUTION_10085, 1);", manager);
            Assert.DoesNotContain("Vous avez gagne", manager);
            Assert.DoesNotContain("RewardWinner(", handler);
            Assert.DoesNotContain("Victoire ! Vous avez vaincu votre cible de Prime de guerre.", handler);
        }

        [Fact]
        public void KolizeumBountyWin_GrantsSamePvpRewardAsHunt()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");
            var rewardManager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("BountyPvpTargetManager.GrantWinnerReward(character, contract);", manager);
            Assert.Contains("ResolvePvpReward(", rewardManager);
            Assert.Contains("NextRewardRoll()", rewardManager);
            Assert.Contains("winner.AddHonor(reward.Honor);", rewardManager);
            Assert.DoesNotContain("WorldAccount.Tokens", rewardManager);
            Assert.DoesNotContain("jetons de compte", rewardManager);
            Assert.Contains("winner.Inventory.AddKamas((ulong)reward.Kamas);", rewardManager);
            Assert.Contains("winner.AddExperience(reward.Experience);", rewardManager);
            Assert.Contains("winner.Inventory.AddItem(galet, reward.GaletReward.Quantity);", rewardManager);
            Assert.Contains("ItemIdEnum.ORDRE_DEXECUTION_10085", rewardManager);
        }

        [Fact]
        public void PvpHuntWin_RestoresThePreviousTargetWhenTheNextOneCannotSpawn()
        {
            var manager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountySlotManager.cs");
            var targetManager = ReadRepositoryFile("server/stump.server.worldserver/game/Bounties/BountyPvpTargetManager.cs");

            Assert.Contains("var previousTarget = BountyPvpTargetManager.GetTargetForSlot(contract.Id);", manager);
            Assert.Contains("BountyPvpTargetManager.TryRestoreTarget(character, contract, previousTarget)", manager);
            Assert.Contains("TryEnsurePvpTarget(character, contract)", manager);
            Assert.Contains("candidateTarget.TargetCellId != previousTarget.TargetCellId", manager);
            Assert.Contains("public static bool TryRestoreTarget(Character owner, BountySlotRecord slot", targetManager);
            Assert.Contains("BountySlotManager.Instance.TryEnsurePvpTarget(owner, slot);", targetManager);
            Assert.Contains("previous.Status = BountyPvpTargetStatus.Spawned;", targetManager);
            Assert.Contains("return SpawnTarget(owner, slot) != null;", targetManager);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}

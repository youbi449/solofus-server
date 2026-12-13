using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BankAccessFeeTests
    {
        [Fact]
        public void OpeningBank_ChargesOneKamaForEachOccupiedSlot()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Exchanges/Bank/BankDialog.cs");

            Assert.Contains("var accessPrice = Character.Bank.GetAccessPrice();", source);
            Assert.Contains("Character.Inventory.Kamas < (ulong)accessPrice", source);
            Assert.Contains("Character.Inventory.SubKamas((ulong)accessPrice);", source);
            Assert.Contains("Vous avez perdu {accessPrice} kamas pour accéder à votre banque.", source);
        }

        [Fact]
        public void BankAccessPrice_IsOneKamaPerOccupiedSlot()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/items/player/Bank.cs");

            Assert.Contains("private const int PricePerItem = 1;", source);
            Assert.Contains("public int GetAccessPrice() => (Items.Count * PricePerItem);", source);
        }

        [Fact]
        public void BankerDialog_SendsTheActualAccessPriceAsItsFirstParameter()
        {
            var composer = ReadRepositoryFile("server/stump.server.worldserver/game/Npcs/Profiles/NpcDialogOverlayComposer.cs");

            Assert.Contains("scene.SceneKey, \"bank:default\"", composer);
            Assert.Contains("var accessPrice = character?.Bank?.GetAccessPrice() ?? 0;", composer);
            Assert.Contains("return new[] { accessPrice.ToString() };", composer);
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

using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Npcs
{
    public sealed class KrtekMineFlowTests
    {
        [Fact]
        public void Baramine_keeps_the_official_entrance_map_and_pickaxe()
        {
            Assert.Equal(1228, KrtekMineFlow.BaramineTemplateId);
            Assert.Equal(164364290, KrtekMineFlow.EntranceMapId);
            Assert.Equal(301, KrtekMineFlow.EntranceCellId);
            Assert.Equal(166461697, KrtekMineFlow.Room1MapId);
            Assert.Equal(166461699, KrtekMineFlow.Room2MapId);
            Assert.Equal(166461701, KrtekMineFlow.Room3MapId);
            Assert.Equal(166462727, KrtekMineFlow.MineMapId);
            Assert.Equal(6666, KrtekMineFlow.KamasCost);
            Assert.Equal((int)ItemIdEnum.MAUVAISE_PIOCHE_1439, KrtekMineFlow.UnluckyPickItemId);
            Assert.Equal(7, KrtekMineFlow.MineMapIds.Length);
        }

        [Theory]
        [InlineData((int)ItemIdEnum.MAUVAISE_PIOCHE_1439, 24, true)]
        [InlineData(1, (int)ItemTypeEnum.PIOCHE, true)]
        [InlineData(312, 39, false)]
        public void Pickaxe_check_accepts_the_unlucky_pick_or_a_pickaxe_type(int itemId, int typeId, bool expected)
        {
            Assert.Equal(expected, KrtekMineFlow.IsPickaxeItem(itemId, typeId));
        }

        [Fact]
        public void Inventory_lists_detect_a_pickaxe_among_other_items()
        {
            Assert.True(KrtekMineFlow.HasRequiredPickaxe(
                new[] { 312, (int)ItemIdEnum.MAUVAISE_PIOCHE_1439 },
                new[] { 39, 21 }));
            Assert.False(KrtekMineFlow.HasRequiredPickaxe(new[] { 312 }, new[] { 39 }));
            Assert.False(KrtekMineFlow.HasRequiredPickaxe(null, null));
        }

        [Fact]
        public void Cooldown_lasts_twenty_four_hours()
        {
            var now = new DateTime(2026, 8, 22, 8, 0, 0, DateTimeKind.Utc);
            var next = KrtekMineFlow.ComputeNextEnterAt(now);
            Assert.Equal(now.AddHours(24), next);
            Assert.True(KrtekMineFlow.IsOnCooldown(now.AddHours(23), next));
            Assert.False(KrtekMineFlow.IsOnCooldown(now.AddHours(24), next));
            Assert.False(KrtekMineFlow.IsOnCooldown(now, null));
        }

        [Fact]
        public void Parser_only_accepts_the_krtek_actions()
        {
            var parser = new KrtekMineReplyParser();
            Assert.True(parser.CanParse(new JObject { ["type"] = "krtek_mine_ask" }));
            Assert.True(parser.CanParse(new JObject { ["type"] = "krtek_mine_enter" }));
            Assert.False(parser.CanParse(new JObject { ["type"] = "teleport" }));
            Assert.False(parser.CanParse(null));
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

using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Npcs
{
    public sealed class BlopDungeonFlowTests
    {
        [Theory]
        [InlineData(166985728, "blop:entry")]
        [InlineData(166990848, "blop:boss-choice")]
        [InlineData(166989826, "blop:boss-end")]
        public void Bibiblop_uses_the_scene_for_its_current_blop_map(int mapId, string expectedScene)
        {
            Assert.True(BlopDungeonFlow.TryGetAutomaticSceneKey(
                BlopDungeonFlow.BibiblopTemplateId,
                mapId,
                out var sceneKey));

            Assert.Equal(expectedScene, sceneKey);
        }

        [Fact]
        public void Other_npcs_do_not_use_the_blop_scene_selector()
        {
            Assert.False(BlopDungeonFlow.TryGetAutomaticSceneKey(31809, BlopDungeonFlow.EntranceMapId, out _));
        }

        [Theory]
        [InlineData("griotte", 1185, 166986754)]
        [InlineData("indigo", 1186, 166985730)]
        [InlineData("coco", 1184, 166988802)]
        [InlineData("reinette", 1187, 166987778)]
        public void Boss_choices_keep_the_runtime_monster_and_map_pair(string key, int monsterId, int mapId)
        {
            Assert.True(BlopDungeonFlow.TryGetBossDestination(key, out var destination));
            Assert.Equal(monsterId, destination.MonsterId);
            Assert.Equal(mapId, destination.MapId);
        }

        [Fact]
        public void Boss_teleport_parser_only_accepts_its_own_action()
        {
            var parser = new BlopBossTeleportReplyParser();

            Assert.True(parser.CanParse(new JObject { ["type"] = "blop_boss_teleport" }));
            Assert.False(parser.CanParse(new JObject { ["type"] = "fight" }));
        }

        [Fact]
        public void Blop_entry_parser_only_accepts_its_own_action()
        {
            var parser = new BlopEntryReplyParser();

            Assert.True(parser.CanParse(new JObject { ["type"] = "blop_entry" }));
            Assert.False(parser.CanParse(new JObject { ["type"] = "dungeon_teleport" }));
        }
    }
}

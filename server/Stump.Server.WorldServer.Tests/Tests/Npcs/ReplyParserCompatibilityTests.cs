using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Npcs
{
    public sealed class ReplyParserCompatibilityTests
    {
        [Theory]
        [InlineData("adventurer")]
        [InlineData("companion")]
        public void Adventurer_parser_accepts_current_and_legacy_action_names(string actionType)
        {
            var parser = new AdventurerReplyParser();

            Assert.True(parser.CanParse(new JObject { ["type"] = actionType }));
        }

        [Theory]
        [InlineData("recruitAdventurer")]
        [InlineData("recruitCompanion")]
        public void Recruitment_parser_accepts_current_and_legacy_action_names(string actionType)
        {
            var parser = new RecruitAdventurerReplyParser();

            Assert.True(parser.CanParse(new JObject { ["type"] = actionType }));
        }

        [Fact]
        public void Mine_cart_parser_only_accepts_its_action()
        {
            var parser = new MineCartReplyParser();

            Assert.True(parser.CanParse(new JObject { ["type"] = "mine_cart" }));
            Assert.False(parser.CanParse(new JObject { ["type"] = "teleport" }));
        }

        [Fact]
        public void Mine_cart_destinations_only_keep_loaded_maps()
        {
            var configured = new[] { 10, 20, 30 };

            var available = MineCartReplyParser.FilterAvailableDestinationIds(
                configured,
                mapId => mapId != 20);

            Assert.Equal(new[] { 10, 30 }, available);
        }

        [Fact]
        public void Mine_cart_orphan_is_recovered_only_without_a_reconnectable_fight()
        {
            Assert.True(MineCartReplyParser.IsOrphanedTravel(MineCartReplyParser.IntermediateMapId, false));
            Assert.False(MineCartReplyParser.IsOrphanedTravel(MineCartReplyParser.IntermediateMapId, true));
            Assert.False(MineCartReplyParser.IsOrphanedTravel(97255955, false));
        }
    }
}

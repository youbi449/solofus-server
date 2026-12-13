using Stump.Server.WorldServer.Game.Guilds;
using Xunit;

namespace Stump.Server.WorldServer.Tests
{
    public class GuildTempleAccessTests
    {
        [Fact]
        public void TempleGuard_ConsumesOneGuildalogemThenOpensTheCreationRoom()
        {
            var consumed = 0;
            var entered = 0;

            var granted = GuildTempleAccess.TryEnterCreationRoom(
                GuildTempleAccess.EntranceMapId,
                () =>
                {
                    consumed++;
                    return true;
                },
                () =>
                {
                    entered++;
                    return true;
                },
                () => consumed--);

            Assert.True(granted);
            Assert.Equal(1, consumed);
            Assert.Equal(1, entered);
        }

        [Fact]
        public void TempleGuard_RefusesEntryWithoutGuildalogem()
        {
            var attempts = 0;
            var entered = 0;

            var granted = GuildTempleAccess.TryEnterCreationRoom(
                GuildTempleAccess.EntranceMapId,
                () =>
                {
                    attempts++;
                    return false;
                },
                () =>
                {
                    entered++;
                    return true;
                },
                () => attempts--);

            Assert.False(granted);
            Assert.Equal(1, attempts);
            Assert.Equal(0, entered);
        }

        [Fact]
        public void TempleGuard_DoesNotConsumeTwiceAfterTheCharacterEntered()
        {
            var currentMapId = GuildTempleAccess.EntranceMapId;
            var consumed = 0;

            Assert.True(GuildTempleAccess.TryEnterCreationRoom(
                currentMapId,
                () =>
                {
                    consumed++;
                    return true;
                },
                () =>
                {
                    currentMapId = GuildTempleAccess.CreationRoomMapId;
                    return true;
                },
                () => consumed--));

            Assert.False(GuildTempleAccess.TryEnterCreationRoom(
                currentMapId,
                () =>
                {
                    consumed++;
                    return true;
                },
                () =>
                {
                    currentMapId = GuildTempleAccess.CreationRoomMapId;
                    return true;
                },
                () => consumed--));

            Assert.Equal(1, consumed);
        }

        [Fact]
        public void TempleGuard_RefundsGuildalogemWhenTeleportFails()
        {
            var guildalogems = 1;

            var granted = GuildTempleAccess.TryEnterCreationRoom(
                GuildTempleAccess.EntranceMapId,
                () =>
                {
                    guildalogems--;
                    return true;
                },
                () => false,
                () => guildalogems++);

            Assert.False(granted);
            Assert.Equal(1, guildalogems);
        }

        [Theory]
        [InlineData(GuildTempleAccess.EntranceMapId, false)]
        [InlineData(12345, false)]
        [InlineData(GuildTempleAccess.CreationRoomMapId, true)]
        public void GuildCreation_IsAuthorizedOnlyInsideTheBookRoom(int mapId, bool expected)
        {
            Assert.Equal(expected, GuildTempleAccess.CanCreateGuild(mapId, false));
        }

        [Fact]
        public void GameMaster_CanCreateGuildOutsideTheBookRoom()
        {
            Assert.True(GuildTempleAccess.CanCreateGuild(12345, true));
        }
    }
}

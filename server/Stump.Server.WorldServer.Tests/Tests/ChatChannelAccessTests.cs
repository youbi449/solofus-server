using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Handlers.Chat;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ChatChannelAccessTests
    {
        [Fact]
        public void Player_DoesNotReceiveAdminChannel()
        {
            var adminChannel = (sbyte)ChatActivableChannelsEnum.CHANNEL_ADMIN;

            Assert.DoesNotContain(adminChannel, ChatHandler.GetEnabledChannels(RoleEnum.Player));
            Assert.Contains(adminChannel, ChatHandler.GetDisallowedChannels(RoleEnum.Player));
        }

        [Theory]
        [InlineData(RoleEnum.Moderator)]
        [InlineData(RoleEnum.Administrator)]
        public void Staff_ReceivesAdminChannel(RoleEnum role)
        {
            var adminChannel = (sbyte)ChatActivableChannelsEnum.CHANNEL_ADMIN;

            Assert.Contains(adminChannel, ChatHandler.GetEnabledChannels(role));
            Assert.DoesNotContain(adminChannel, ChatHandler.GetDisallowedChannels(role));
        }
    }
}

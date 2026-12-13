using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Npcs
{
    public sealed class NpcDialogOverlayPacketTests
    {
        [Fact]
        public void Dynamic_dialog_does_not_publish_missing_resolved_text()
        {
            var packet = NpcDialogOverlayPacket.CreateDynamic(
                134,
                "default",
                460,
                TextManager.MissingTextPlaceholder,
                new List<NpcDialogOverlayPacket.OverlayReply>
                {
                    new NpcDialogOverlayPacket.OverlayReply(
                        1,
                        387,
                        TextManager.MissingTextPlaceholder,
                        new JObject { ["type"] = "teleport" },
                        true)
                });

            Assert.Equal(string.Empty, packet.ResolvedText);
            Assert.Equal(string.Empty, packet.Replies[0].ResolvedText);
        }
    }
}

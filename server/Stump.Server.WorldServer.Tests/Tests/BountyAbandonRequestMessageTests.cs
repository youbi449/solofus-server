using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyAbandonRequestMessageTests
    {
        [Fact]
        public void RequestPacket_RoundTripsTheQuestId()
        {
            var original = new BountyAbandonRequestMessage(31042);
            byte[] payload;

            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new BountyAbandonRequestMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(9002u, decoded.MessageId);
            Assert.Equal((ushort)31042, decoded.QuestId);
        }
    }
}

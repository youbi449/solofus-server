using Stump.Core.IO;
using Stump.Server.BaseServer.Network;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Network
{
    public sealed class MessagePartTests
    {
        [Fact]
        public void Build_ReadsHighMessageIdsFromTheUnsignedStaticHeader()
        {
            // 9002 << 2 | 1, followed by sequence id, one-byte length and
            // the var-ushort payload for quest id 31042.
            var packet = new byte[]
            {
                0x8C, 0xA9,
                0x00, 0x00, 0x00, 0x00,
                0x03,
                0xC2, 0xF2, 0x01,
            };
            var messagePart = new MessagePart(readData: false);

            using (var reader = new FastBigEndianReader(packet))
            {
                Assert.True(messagePart.Build(reader));
            }

            Assert.Equal(0x8CA9, messagePart.Header);
            Assert.Equal(9002, messagePart.MessageId);
            Assert.Equal(1, messagePart.LengthBytesCount);
            Assert.Equal(3, messagePart.Length);
        }
    }
}

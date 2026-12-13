using Stump.Server.WorldServer.Services;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class TextEncodingRepairTests
    {
        [Fact]
        public void NormalizeVisibleText_RepairsDoubleUtf8CiteDAstrubFromLangs()
        {
            // langs.Id 4338 HEX 436974C383C2A9... stored as double UTF-8 of "Cité d'Astrub"
            var fromDb = System.Text.Encoding.UTF8.GetString(
                new byte[] { 0x43, 0x69, 0x74, 0xC3, 0x83, 0xC2, 0xA9, 0x20, 0x64, 0x27, 0x41, 0x73, 0x74, 0x72, 0x75, 0x62 });

            Assert.Equal("Cité d'Astrub", TextEncodingRepair.NormalizeVisibleText(fromDb));
        }

        [Fact]
        public void NormalizeVisibleText_LeavesAsciiZoneNameAlone()
        {
            Assert.Equal("Calanques d'Astrub",
                TextEncodingRepair.NormalizeVisibleText("Calanques d'Astrub"));
        }
    }
}

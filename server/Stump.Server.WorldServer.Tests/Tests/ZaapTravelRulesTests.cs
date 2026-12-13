using Stump.Server.WorldServer.Game.Dialogs.Interactives;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class ZaapTravelRulesTests
    {
        [Fact]
        public void RegularPlayer_CanTravelBetweenZaapsOnTheSameWorldMap()
        {
            Assert.True(ZaapTravelRules.CanTravel(1, 1, false));
        }

        [Fact]
        public void RegularPlayer_CannotTravelFromIncarnamToTheWorldOfTwelve()
        {
            Assert.False(ZaapTravelRules.CanTravel(2, 1, false));
        }

        [Fact]
        public void RegularPlayer_CannotTravelBetweenDifferentDimensions()
        {
            Assert.False(ZaapTravelRules.CanTravel(3, 4, false));
        }

        [Fact]
        public void GameMaster_CanTravelBetweenWorldMaps()
        {
            Assert.True(ZaapTravelRules.CanTravel(2, 1, true));
        }

        [Fact]
        public void HavenBag_OnlyOffersZaapsFromTheWorldMapBeforeEntering()
        {
            Assert.True(ZaapTravelRules.CanTravelFromHavenBag(
                ZaapTravelRules.WorldOfTwelveWorldMap,
                ZaapTravelRules.WorldOfTwelveWorldMap,
                false));
            Assert.False(ZaapTravelRules.CanTravelFromHavenBag(
                ZaapTravelRules.WorldOfTwelveWorldMap,
                ZaapTravelRules.IncarnamWorldMap,
                false));
            Assert.True(ZaapTravelRules.CanTravelFromHavenBag(
                ZaapTravelRules.IncarnamWorldMap,
                ZaapTravelRules.IncarnamWorldMap,
                false));
            Assert.False(ZaapTravelRules.CanTravelFromHavenBag(
                ZaapTravelRules.IncarnamWorldMap,
                ZaapTravelRules.WorldOfTwelveWorldMap,
                false));
            Assert.False(ZaapTravelRules.CanTravelFromHavenBag(3, 4, false));
        }

        [Fact]
        public void HavenBag_GameMaster_CanTravelBetweenWorldMaps()
        {
            Assert.True(ZaapTravelRules.CanTravelFromHavenBag(
                ZaapTravelRules.WorldOfTwelveWorldMap,
                ZaapTravelRules.IncarnamWorldMap,
                true));
        }

        [Fact]
        public void ResolveSourceWorldMap_IndoorMap_UsesSuperAreaWorldMap()
        {
            Assert.Equal(
                ZaapTravelRules.WorldOfTwelveWorldMap,
                ZaapTravelRules.ResolveSourceWorldMap(-1, ZaapTravelRules.WorldOfTwelveWorldMap));
            Assert.Equal(
                ZaapTravelRules.IncarnamWorldMap,
                ZaapTravelRules.ResolveSourceWorldMap(-1, ZaapTravelRules.IncarnamWorldMap));
            Assert.Equal(
                ZaapTravelRules.WorldOfTwelveWorldMap,
                ZaapTravelRules.ResolveSourceWorldMap(
                    ZaapTravelRules.WorldOfTwelveWorldMap,
                    ZaapTravelRules.IncarnamWorldMap));
        }

        [Fact]
        public void HavenBag_FromIndoorWorldOfTwelve_OffersWorldOfTwelveZaaps()
        {
            var source = ZaapTravelRules.ResolveSourceWorldMap(-1, ZaapTravelRules.WorldOfTwelveWorldMap);

            Assert.True(ZaapTravelRules.CanTravelFromHavenBag(
                source, ZaapTravelRules.WorldOfTwelveWorldMap, false));
            Assert.False(ZaapTravelRules.CanTravelFromHavenBag(
                source, ZaapTravelRules.IncarnamWorldMap, false));
        }

        [Fact]
        public void HavenBag_RawIndoorWorldMap_BlocksAllWorldOfTwelveZaaps()
        {
            // Regression guard: map.WorldMap == -1 must not be used raw.
            Assert.False(ZaapTravelRules.CanTravelFromHavenBag(
                -1, ZaapTravelRules.WorldOfTwelveWorldMap, false));
        }
    }
}

using System;
using System.IO;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class DungeonMonsterGroupAlternativesTests
    {
        private static readonly int[] DungeonKeys = { 1, 5, 6, 7, 8 };

        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 1)]
        [InlineData(3, 1)]
        [InlineData(4, 1)]
        [InlineData(5, 5)]
        [InlineData(6, 6)]
        [InlineData(7, 7)]
        [InlineData(8, 8)]
        public void SelectKey_MatchesPartySize_UsingSoloPackUntilFive(int partySize, int expectedKey)
        {
            Assert.Equal(expectedKey, DungeonAlternativeGroupRules.SelectKey(DungeonKeys, partySize));
        }

        [Theory]
        [InlineData(1, 4)]
        [InlineData(3, 4)]
        [InlineData(4, 4)]
        [InlineData(5, 5)]
        [InlineData(7, 7)]
        public void SelectWaveSpawnCount_MatchesPartySize_WithMinimumFour(int partySize, int expectedCount)
        {
            Assert.Equal(expectedCount, DungeonAlternativeGroupRules.SelectWaveSpawnCount(partySize));
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(4, 1)]
        [InlineData(5, 5)]
        [InlineData(7, 7)]
        public void SelectWaveCompositionKey_UsesSoloTableBelowFive(int partySize, int expectedKey)
        {
            Assert.Equal(expectedKey, DungeonAlternativeGroupRules.SelectWaveCompositionKey(partySize));
        }

        [Fact]
        public void CountPartyMembers_IgnoresNullAndEmpty()
        {
            Assert.Equal(0, DungeonAlternativeGroupRules.CountPartyMembers(null));
            Assert.Equal(0, DungeonAlternativeGroupRules.CountPartyMembers(Array.Empty<Stump.Server.WorldServer.Game.Actors.Fight.FightActor>()));
            Assert.False(DungeonAlternativeGroupRules.IsPartyMember(null));
        }

        [Fact]
        public void FightWith_AppliesAlternativesAfterAdventurersJoin()
        {
            var method = ReadFightWithMethod();

            var createIdx = method.IndexOf("CreateFighters(fight.DefendersTeam)", StringComparison.Ordinal);
            var addChallengerIdx = method.IndexOf("fight.ChallengersTeam.AddFighter", StringComparison.Ordinal);
            var afterIdx = method.IndexOf("AfterChallengersJoined(fight)", StringComparison.Ordinal);
            var startPlacementIdx = method.IndexOf("fight.StartPlacement()", StringComparison.Ordinal);

            Assert.True(createIdx >= 0, "CreateFighters call was not found.");
            Assert.True(addChallengerIdx > createIdx, "Challengers must join after CreateFighters so listeners exist.");
            Assert.True(afterIdx > addChallengerIdx, "Party composition must be applied after adventurers join with the owner.");
            Assert.True(startPlacementIdx > afterIdx, "Placement must start after the matching dungeon pack is applied.");
        }

        [Fact]
        public void Alternatives_DoNotPlaceSoloPackBeforePartyIsKnown()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Monsters/MonsterGroupWithAlternatives.cs");

            Assert.Contains("return Enumerable.Empty<MonsterFighter>()", source.Replace("\r\n", "\n"));
            Assert.Contains("ApplyPartyComposition", source);
            Assert.Contains("FightState.NotStarted", source);
        }

        [Fact]
        public void FighterRemoved_NotifiesClientBeforePlacementStarts()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/fights/Fight.cs")
                .Replace("\r\n", "\n");
            var methodStart = source.IndexOf("protected virtual void OnFighterRemoved(FightTeam team, FightActor actor)", StringComparison.Ordinal);
            Assert.True(methodStart >= 0, "OnFighterRemoved was not found.");
            var methodEnd = source.IndexOf("protected virtual void OnSummonRemoved", methodStart, StringComparison.Ordinal);
            var method = source.Substring(methodStart, methodEnd - methodStart);

            Assert.Contains("case FightState.NotStarted:", method);
            Assert.Contains("SendGameFightRemoveTeamMemberMessage", method);
        }

        [Fact]
        public void Waves_CountAdventurersAsPartyMembers()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/fights/Fight.cs")
                .Replace("\r\n", "\n");

            Assert.Contains("GetDungeonPartySize()", source);
            Assert.Contains("DungeonAlternativeGroupRules.CountPartyMembers(ChallengersTeam.Fighters)", source);
            Assert.Contains("DungeonAlternativeGroupRules.SelectWaveSpawnCount(partySize)", source);
            Assert.DoesNotContain("OfType<CharacterFighter>().Count()", source.Substring(
                source.IndexOf("public void DeadWaveSpawn()", StringComparison.Ordinal)));
        }

        private static string ReadFightWithMethod()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Monsters/MonsterGroup.cs");

            var methodStart = source.IndexOf("public void FightWith(Character character)", StringComparison.Ordinal);
            Assert.True(methodStart >= 0, "FightWith owner was not found.");

            var methodEnd = source.IndexOf("protected virtual FightPvM CreatePvMFight()", methodStart, StringComparison.Ordinal);
            Assert.True(methodEnd > methodStart, "FightWith boundary was not found.");

            return source.Substring(methodStart, methodEnd - methodStart).Replace("\r\n", "\n");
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

            throw new FileNotFoundException(relativePath);
        }
    }
}

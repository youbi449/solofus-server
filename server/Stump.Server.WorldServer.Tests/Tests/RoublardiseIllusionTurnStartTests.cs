using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// Roublardise (spell 2763) creates SummonedImage illusions and skips the caster turn.
    /// Allies never receive GameActionFightSummon for the illusion on the real teleport cell.
    /// Sending GameFightTurnStart for that SummonedImage makes the client NPE in
    /// FightBattleFrame / TurnStart (null entity look).
    /// </summary>
    public class RoublardiseIllusionTurnStartTests
    {
        [Fact]
        public void Fight_DoesNotSendTurnStart_ForSummonedImage_LikeSummonedBomb()
        {
            var fight = ReadWorldServerFile("game", "fights", "Fight.cs");
            var image = ReadWorldServerFile("game", "actors", "Fight", "SummonedImage.cs");
            var illusions = ReadWorldServerFile("game", "effects", "handlers", "Spells", "Summon", "Illusions.cs");

            Assert.Contains("public override bool CanPlay() => false;", image);
            Assert.Contains("SendGameActionFightSummonMessage(character.Client, summon)", illusions);
            Assert.Contains("!character.Fighter.IsFriendlyWith(Caster)", illusions);

            // Same contract as SummonedBomb: silent server-side turn, no client TurnStart.
            Assert.Contains(
                "if (!(FighterPlaying is SummonedBomb) && !(FighterPlaying is SummonedImage))",
                fight);
            Assert.Contains("SendGameFightTurnStartMessage(Clients, FighterPlaying.Id", fight);
        }

        private static string ReadWorldServerFile(params string[] parts)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var pathParts = new string[parts.Length + 2];
                pathParts[0] = "server";
                pathParts[1] = "stump.server.worldserver";
                Array.Copy(parts, 0, pathParts, 2, parts.Length);

                var path = Path.Combine(directory.FullName, Path.Combine(pathParts));
                if (File.Exists(path))
                    return File.ReadAllText(path);

                directory = directory.Parent;
            }

            throw new FileNotFoundException(Path.Combine(parts));
        }
    }
}

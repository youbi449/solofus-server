using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class EnutrofSummonHealTriggerTests
    {
        [Fact]
        public void EnutrofSummonPainBearer_HealsOnlyWhenDamagedByAlly()
        {
            var source = ReadWorldServerFile("Game", "Effects", "Handlers", "Spells", "Heal", "GiveHpWhenAttack.cs");

            var allyOnlyBranch = source.IndexOf("BuffTriggerType.OnDamagedByAlly", StringComparison.Ordinal);
            var fallbackBranch = source.IndexOf("BuffTriggerType.AfterDamaged", StringComparison.Ordinal);
            var fraschSpell = source.IndexOf("SpellIdEnum.FRASCH_9556", StringComparison.Ordinal);

            Assert.True(allyOnlyBranch >= 0, "The ally-only trigger branch should exist.");
            Assert.True(fallbackBranch > allyOnlyBranch, "The generic damage trigger should remain the fallback.");
            Assert.True(fraschSpell >= 0, "Enutrof summon Souffre douleur should be explicitly ally-only.");
            Assert.True(fraschSpell < allyOnlyBranch, "FRASCH_9556 must be routed into the ally-only trigger branch.");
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

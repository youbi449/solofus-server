using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class RecipeClientServerContractTests
    {
        private const string MigrationPath =
            "SQL/migrations/20260801_sync_recipes_with_public_client.sql";
        private const string SecretRecipeMigrationPath =
            "SQL/migrations/20260802_sync_secret_boot_recipes_with_public_client.sql";
        private const string ClientSnapshotPath =
            "server/Stump.Server.WorldServer.Tests/TestData/PublicClientRecipes2514.txt";


        [Fact]
        public void PublicClientSnapshot_RecordsItsManifestProvenance()
        {
            var snapshot = ReadRepositoryFile(ClientSnapshotPath);

            Assert.Contains("# releaseVersion=0.1.0-beta.20", snapshot);
            Assert.Contains("# gameVersion=2.51.4", snapshot);
            Assert.Contains(
                "# recipesSha256=2310b72181d5fc390c7ffe331b63c854b5cfdf3003381190a03c1b23934f3f5d",
                snapshot);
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

            throw new FileNotFoundException(
                $"Unable to locate repository file '{relativePath}'.");
        }
    }
}

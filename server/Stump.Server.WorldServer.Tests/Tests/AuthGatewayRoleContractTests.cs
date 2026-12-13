using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class AuthGatewayRoleContractTests
    {
        [Fact]
        public void AuthGateway_ExposesThePersistentGameRoleMutation()
        {
            var source = ReadRepositoryFile("server/Stump.Server.AuthServer/Gateway/AuthGatewayServer.cs");

            Assert.Contains("roleAction == \"role\"", source);
            Assert.Contains("case \"role\":", source);
            Assert.Contains("account.Role = role;", source);
            Assert.Contains("IsValidGameRole", source);
            Assert.Contains("RoleResponse", source);
            Assert.Contains("IOTaskPool", source);
            Assert.DoesNotContain("ThreadPool.QueueUserWorkItem", source);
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

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}

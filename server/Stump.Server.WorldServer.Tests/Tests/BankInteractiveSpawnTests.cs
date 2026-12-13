using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BankInteractiveSpawnTests
    {


        [Fact]
        public void BankDialogOverlay_ProvidesTheClientReplyPair()
        {
            var overlayService = ReadRepositoryFile("server/stump.server.worldserver/Services/ClientOverlayService.cs");
            var methodStart = overlayService.IndexOf("public void SendNpcDialogOverlay", StringComparison.Ordinal);
            var methodEnd = overlayService.IndexOf("public void SendQuestOverlay", methodStart, StringComparison.Ordinal);
            var method = overlayService.Substring(methodStart, methodEnd - methodStart);

            Assert.Contains("dialogReplies", method);
            Assert.Contains("reply.ReplyId", method);
            Assert.Contains("reply.TextId", method);
            Assert.Contains("SendOverlay(client, \"Npcs\", npcItems)", method);
        }



        [Fact]
        public void DecorativeExit_DoesNotUseSkillIdAsInteractiveType()
        {
            var interactiveObject = ReadRepositoryFile("server/stump.server.worldserver/game/Interactives/InteractiveObject.cs");
            var methodStart = interactiveObject.IndexOf("private int ResolveElementTypeId()", StringComparison.Ordinal);
            var methodEnd = interactiveObject.IndexOf("public InteractiveElement GetInteractiveElement", methodStart, StringComparison.Ordinal);
            var method = interactiveObject.Substring(methodStart, methodEnd - methodStart);

            Assert.Contains("skill.SkillTemplate?.InteractiveId", method);
            Assert.DoesNotContain("return (int)SkillTemplateEnum.POINT_OUT_AN_EXIT;", method);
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

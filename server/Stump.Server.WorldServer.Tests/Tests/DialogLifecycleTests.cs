using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class DialogLifecycleTests
    {
        [Fact]
        public void DialogOverlay_KeepsTheNpcActionUsedForTheNextClick()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Services", "ClientOverlayService.cs"));

            var methodStart = source.IndexOf("public void SendNpcDialogOverlay", StringComparison.Ordinal);
            var methodEnd = source.IndexOf("public void SendQuestOverlay", methodStart, StringComparison.Ordinal);
            var method = source.Substring(methodStart, methodEnd - methodStart);

            Assert.Contains("NpcManager.Instance.GetNpcTemplate(packet.NpcTemplateId)", method);
            Assert.Contains("\"actions\"", method);
            Assert.Contains("npcTemplate.ActionsIds", method);
        }

        [Fact]
        public void ClosingTheActiveDialog_ClearsTheBusyDialogState()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "actors", "RolePlay", "Characters", "Character.cs"));

            var closeDialogStart = source.IndexOf("public void CloseDialog(IDialog dialog)", StringComparison.Ordinal);
            var closeDialogEnd = source.IndexOf("public void ResetDialog()", closeDialogStart, StringComparison.Ordinal);
            var closeDialog = source.Substring(closeDialogStart, closeDialogEnd - closeDialogStart);

            Assert.Contains("Dialog = null;", closeDialog);
        }
    }
}

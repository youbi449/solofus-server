using System;
using System.Collections.Generic;
using System.IO;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class QuestFollowedQuestTests
    {
        [Fact]
        public void ObjectiveSpecificUnfollow_ReturnsBeforeChangingFollowedQuest()
        {
            var client = new TestWorldClient();
            client.Character = new Character(
                new CharacterRecord { Id = 1, Name = "test" },
                client);

            ContextRoleplayHandler.HandleUnfollowQuestObjectiveRequestMessage(
                client,
                new UnfollowQuestObjectiveRequestMessage(123, 456));

            Assert.Empty(client.SentMessages);
        }

        [Fact]
        public void ObjectiveSpecificUnfollow_DoesNotDeleteWholeFollowedQuest()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Context/RolePlay/ContextRoleplayQuestHandler.cs");
            var handlerStart = source.IndexOf(
                "[WorldHandler(UnfollowQuestObjectiveRequestMessage.Id)]",
                StringComparison.Ordinal);

            Assert.True(handlerStart >= 0, "The unfollow handler was not found.");

            var handler = source.Substring(handlerStart);
            var gate = "if (message.ObjectiveId != FollowAllQuestObjectives)";
            var gateIndex = handler.IndexOf(gate, StringComparison.Ordinal);
            var bountyLookupIndex = handler.IndexOf("var activeBounty", StringComparison.Ordinal);

            Assert.True(gateIndex >= 0,
                "An objective-specific unfollow must be separated from a whole-quest unfollow.");
            Assert.True(bountyLookupIndex >= 0, "The bounty lookup was not found.");
            Assert.True(gateIndex < bountyLookupIndex,
                "The objective-specific gate must run before any whole-quest removal path.");

            var objectiveSpecificBranch = handler.Substring(gateIndex, bountyLookupIndex - gateIndex);
            Assert.Contains("return;", objectiveSpecificBranch);
            Assert.DoesNotContain("RemoveFollowedQuest", objectiveSpecificBranch);
            Assert.DoesNotContain("FollowedQuestsMessage(new QuestActiveDetailedInformations[0])",
                objectiveSpecificBranch);
            Assert.DoesNotContain("CompassResetMessage", objectiveSpecificBranch);
        }

        [Fact]
        public void QuestListRequest_SendsBountyOverlaysBeforeActiveIds()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Context/RolePlay/ContextRoleplayQuestHandler.cs");
            var methodStart = source.IndexOf(
                "public static void HandleQuestListRequestMessage",
                StringComparison.Ordinal);
            Assert.True(methodStart >= 0, "QuestListRequest handler was not found.");

            var nextHandler = source.IndexOf("[WorldHandler(", methodStart + 1, StringComparison.Ordinal);
            var method = nextHandler > methodStart
                ? source.Substring(methodStart, nextHandler - methodStart)
                : source.Substring(methodStart);

            Assert.Contains("SendBountyOverlays(client, activeBounties)", method);
            Assert.Contains("GetBountyQuestInformations(client, bounty)", method);
            Assert.DoesNotContain("skip bounty overlays/ids", method);
            var overlayIndex = method.IndexOf("SendBountyOverlays(client, activeBounties)", StringComparison.Ordinal);
            var addIndex = method.IndexOf("activeSlim.Add(bountyInfo)", StringComparison.Ordinal);
            Assert.True(overlayIndex >= 0 && addIndex > overlayIndex,
                "Bounty overlays must be sent before bounty quest ids are added to QuestListMessage.");
        }

        [Fact]
        public void Login_DoesNotSendFollowedQuestsDuringCharacterLoading()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/Handlers/Characters/CharacterChoiceHandler.cs");
            Assert.Contains("skip CharacterLoadingComplete send", source);
            Assert.DoesNotContain(
                "SendFollowedQuestsMessage(client);",
                source.Substring(source.IndexOf("SendCharacterLoadingCompleteMessage", StringComparison.Ordinal)));
        }

        [Fact]
        public void Login_SendsFollowedQuestsAfterCharacterIsInWorld()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/Character.cs");
            var delayedStart = source.IndexOf("Area.CallDelayed(500", StringComparison.Ordinal);
            Assert.True(delayedStart >= 0, "LogIn delayed send was not found.");
            var delayed = source.Substring(delayedStart, 900);
            Assert.Contains("SendFollowedQuestsMessage(Client)", delayed);
            Assert.Contains("SendRecipeBankSnapshotMessage(this)", delayed);
        }



        [Fact]
        public void WorldServerDbExecutor_DispatchesDatabaseWorkToIoPool()
        {
            var ioPool = new Stump.Core.Threading.SelfRunningTaskPool(1, "quest-db-test");
            ioPool.Start();

            try
            {
                var executedInIoPool = WorldServerDbExecutor.Execute(ioPool, () => ioPool.IsInContext);

                Assert.True(executedInIoPool);
            }
            finally
            {
                ioPool.Stop(true);
            }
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

        private sealed class TestWorldClient : WorldClient
        {
            public TestWorldClient()
                : base("test")
            {
            }

            public List<Message> SentMessages { get; } = new List<Message>();

            public override void Send(Message message)
            {
                SentMessages.Add(message);
            }
        }
    }
}

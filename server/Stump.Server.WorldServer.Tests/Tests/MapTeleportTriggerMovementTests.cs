using System;
using System.IO;
using System.Runtime.Serialization;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Context;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class MapTeleportTriggerMovementTests
    {
        [Fact]
        public void DecorativeExitCells_AreAdvertisedAsWalkableToTheClient()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Maps", "Map.cs"));

            Assert.Contains("GetTriggers().Where(x => x is TeleportTrigger)", source);
            Assert.Contains("mapObstacles.Add(new MapObstacle((ushort)trigger.Position.Cell.Id,", source);
            Assert.Contains("(sbyte)MapObstacleStateEnum.OBSTACLE_OPENED));", source);
            Assert.Contains("OfType<SkillTeleport>()", source);
            Assert.Contains("string.IsNullOrEmpty(x.ItemsParameter)", source);
            Assert.Contains("return Map.IsCellWalkable(Map.Cells[cell])", source);
        }

        [Fact]
        public void MovementRequest_DoesNotApplyTeleportTriggerBeforeArrival()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs"));

            var requestHelperStart = source.IndexOf("private static bool TryApplyUnreachableTeleport", StringComparison.Ordinal);
            var movementFallbackStart = source.IndexOf("private static bool TryStartDecorativeExitMovement", requestHelperStart, StringComparison.Ordinal);
            Assert.True(requestHelperStart >= 0);
            Assert.True(movementFallbackStart > requestHelperStart);
            var requestHelper = source.Substring(requestHelperStart, movementFallbackStart - requestHelperStart);
            Assert.Contains("if (movements.Length != 1)", requestHelper);
            Assert.Contains("TryStartDecorativeExitMovement(character, targetCell)", requestHelper);
            Assert.DoesNotContain("TeleportTrigger", requestHelper);
            Assert.DoesNotContain("teleport.Apply", requestHelper);
            Assert.DoesNotContain("SkillTeleport", requestHelper);
            Assert.DoesNotContain("character.Teleport", requestHelper);
        }

        [Fact]
        public void RejectedSingleCellMovement_StartsMovementInsteadOfTeleporting()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs"));

            var helperStart = source.IndexOf("private static bool TryStartDecorativeExitMovement", StringComparison.Ordinal);
            var completionHelperStart = source.IndexOf("private static bool TryApplyDecorativeExitAtCurrentCell", helperStart, StringComparison.Ordinal);
            Assert.True(helperStart >= 0);
            Assert.True(completionHelperStart > helperStart);

            var helper = source.Substring(helperStart, completionHelperStart - helperStart);
            Assert.Contains("new Pathfinder(character.Map.CellsInfoProvider)", helper);
            Assert.Contains("pathfinder.FindPath(character.Cell.Id, targetCell.Id, true)", helper);
            Assert.Contains("character.StartMove(path)", helper);
            Assert.DoesNotContain("character.Teleport", helper);
        }

        [Fact]
        public void TeleportSkill_UsesTheClientExitTemplateByDefault()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Interactives", "Skills", "SkillTeleport.cs"));

            Assert.Contains(": base(id, record, interactiveObject, (int)SkillTemplateEnum.POINT_OUT_AN_EXIT)", source);
        }

        [Fact]
        public void DecorativeExit_IsAppliedAfterTheRequestedMovementFinishes()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs"));

            var stopMoveIndex = source.IndexOf("client.Character.StopMove();", StringComparison.Ordinal);
            var exitIndex = source.IndexOf("TryApplyDecorativeExitAtCurrentCell(client.Character)", StringComparison.Ordinal);

            Assert.True(stopMoveIndex >= 0);
            Assert.True(exitIndex > stopMoveIndex);
            Assert.Contains("entry.Position.Cell.Id == character.Cell.Id", source);
            Assert.Contains("SkillTemplateEnum.POINT_OUT_AN_EXIT", source);
        }

        [Fact]
        public void MovementConfirmation_DoesNotApplyASecondExitAfterATeleportTriggerChangedTheMap()
        {
            var sourceMap = CreateMapWithoutRuntimeData();
            var destinationMap = CreateMapWithoutRuntimeData();
            var client = new TestWorldClient();
            var character = new TeleportingOnStopCharacter(client, sourceMap, destinationMap);
            client.Character = character;

            ContextHandler.HandleGameMapMovementConfirmMessage(
                client,
                new GameMapMovementConfirmMessage());

            Assert.Equal(1, character.StopMoveCount);
            Assert.Same(destinationMap, character.Map);
        }

        [Fact]
        public void MovementConfirmation_ContinuesFollowAfterATeleportTriggerChangedTheMap()
        {
            var sourceMap = CreateMapWithoutRuntimeData();
            var destinationMap = CreateMapWithoutRuntimeData();
            var client = new TestWorldClient();
            var character = new TeleportingOnStopCharacter(client, sourceMap, destinationMap)
            {
                followMap = destinationMap
            };
            client.Character = character;

            ContextHandler.HandleGameMapMovementConfirmMessage(
                client,
                new GameMapMovementConfirmMessage());

            Assert.Null(character.followMap);
            Assert.Equal(2, character.StopMoveCount);
            Assert.Same(destinationMap, character.Map);
        }

        [Fact]
        public void TeleportExit_IsHandledBeforeTheGenericMovementLock()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs"));

            var teleportIndex = source.IndexOf("if (TryApplyUnreachableTeleport(client, message))", StringComparison.Ordinal);
            var movementLockIndex = source.IndexOf("if (!client.Character.CanMove())", StringComparison.Ordinal);

            Assert.True(teleportIndex >= 0);
            Assert.True(movementLockIndex >= 0);
            Assert.True(teleportIndex < movementLockIndex);
        }

        [Fact]
        public void MovementRequest_ClosesStaleNpcDialogBeforeContinuingToMovement()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs"));

            var closeDialogIndex = source.IndexOf(
                "if (client.Character.IsDialoging() && !client.Character.IsFighting())",
                StringComparison.Ordinal);

            Assert.True(closeDialogIndex >= 0);

            var leaveDialogIndex = source.IndexOf("client.Character.LeaveDialog();", closeDialogIndex, StringComparison.Ordinal);
            var clearMovingIndex = source.IndexOf("if (client.Character.IsMoving())", leaveDialogIndex, StringComparison.Ordinal);
            var movementLockIndex = source.IndexOf("if (!client.Character.CanMove())", clearMovingIndex, StringComparison.Ordinal);
            var noMovementIndex = source.IndexOf("SendGameMapNoMovementMessage", movementLockIndex, StringComparison.Ordinal);
            var movementPathIndex = source.IndexOf("var movementPath = Path.BuildFromCompressedPath", noMovementIndex, StringComparison.Ordinal);

            Assert.True(leaveDialogIndex > closeDialogIndex);
            Assert.True(clearMovingIndex > leaveDialogIndex);
            Assert.Contains("client.Character.StopMove(client.Character.Position);", source.Substring(clearMovingIndex, movementLockIndex - clearMovingIndex));
            Assert.True(movementLockIndex > clearMovingIndex);
            Assert.True(noMovementIndex > movementLockIndex);
            Assert.True(movementPathIndex > noMovementIndex);
        }


        [Fact]
        public void DecorativeExitSkill_DirectActivationStartsMovementWithoutAnActionError()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Maps", "Map.cs"));

            Assert.Contains("skill is SkillTeleport teleport", source);
            Assert.Contains("SkillTemplateEnum.POINT_OUT_AN_EXIT", source);
            Assert.Contains("TryStartDecorativeExitMovement(character, teleport)", source);
            Assert.Contains("new Pathfinder(CellsInfoProvider)", source);
            Assert.DoesNotContain("SendInteractiveUseErrorMessage(character.Client, elementId, skillId);", source.Substring(
                source.IndexOf("if (skill is SkillTeleport teleport", StringComparison.Ordinal),
                source.IndexOf("OnInteractiveUsed(character", StringComparison.Ordinal) -
                source.IndexOf("if (skill is SkillTeleport teleport", StringComparison.Ordinal)));
            Assert.DoesNotContain("character.Teleport(teleport.GetPosition(), false)", source);
        }

        [Fact]
        public void DirectDecorativeExitHandling_DoesNotChangeOtherInteractiveActions()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Maps", "Map.cs"));

            var exitIndex = source.IndexOf("if (skill is SkillTeleport teleport", StringComparison.Ordinal);
            var normalUseIndex = source.IndexOf("OnInteractiveUsed(character", StringComparison.Ordinal);

            Assert.True(exitIndex >= 0);
            Assert.True(normalUseIndex > exitIndex);
            Assert.Contains("var delay = skill.StartExecute(character);", source.Substring(normalUseIndex));
        }

        [Fact]
        public void DecorativeExitSkill_IsHandledByMovementConfirmation()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Maps", "Map.cs"));

            Assert.Contains("client.Character.StopMove();", File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs")));
            Assert.Contains("character.Teleport(teleportSkill.GetPosition(), false)", File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "Handlers", "Context", "ContextHandler.cs")));
        }

        [Fact]
        public void DecorativeExitElement_IsMarkedForTheClient()
        {
            var source = File.ReadAllText(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "stump.server.worldserver", "game", "Interactives", "InteractiveObject.cs"));

            Assert.Contains("skill.SkillTemplate?.InteractiveId", source);
            Assert.DoesNotContain("return (int)SkillTemplateEnum.POINT_OUT_AN_EXIT;", source);
        }


        private static Map CreateMapWithoutRuntimeData()
        {
            return (Map)FormatterServices.GetUninitializedObject(typeof(Map));
        }

        private sealed class TestWorldClient : WorldClient
        {
            public TestWorldClient()
                : base("test")
            {
            }
        }

        private sealed class TeleportingOnStopCharacter : Character
        {
            private readonly Map m_destinationMap;

            public TeleportingOnStopCharacter(WorldClient client, Map sourceMap, Map destinationMap)
                : base(new CharacterRecord { Id = 1, Name = "test" }, client)
            {
                m_destinationMap = destinationMap;
                Position = new ObjectPosition(sourceMap, new Cell(9) { Id = 410 });
            }

            public int StopMoveCount { get; private set; }

            public override bool StopMove()
            {
                StopMoveCount++;
                Map = m_destinationMap;
                return true;
            }
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Stump.Core.IO;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Database.World.Maps;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Handlers.Context;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class StuckRoleplayMovementTests
    {
        [Fact]
        public void TeleportDuringMovement_DoesNotCompleteTheUnreachedPath()
        {
            var sourceMap = CreateOpenMap();
            var destinationMap = CreateOpenMap();
            var client = new RecordingWorldClient();
            var character = new Character(new CharacterRecord { Id = 1, Name = "test" }, client);
            SetPosition(character, new ObjectPosition(sourceMap, sourceMap.Cells[0]));
            client.Character = character;
            ForceMovingState(character, new Path(sourceMap,
                new[] { sourceMap.Cells[0], sourceMap.Cells[1], sourceMap.Cells[2] }));
            bool? movementCanceled = null;
            character.StopMoving += (actor, path, canceled) => movementCanceled = canceled;

            // The fake map has no actor registration, so the teleport is rejected
            // after its movement cleanup. That cleanup must keep the actual cell.
            Assert.False(character.Teleport(new ObjectPosition(destinationMap, destinationMap.Cells[50])));
            Assert.False(character.IsMoving());
            Assert.True(movementCanceled);
            Assert.Same(sourceMap, character.Map);
            Assert.Equal(0, character.Cell.Id);
        }

        [Fact]
        public void CancelWithCellOutsidePath_ThenMovementRequest_RecoversCanMove()
        {
            var map = CreateOpenMap();
            var actor = new TestContextActor(map, map.Cells[0]);
            var path = new Path(map, new[] { map.Cells[0], map.Cells[1], map.Cells[2] });

            Assert.True(actor.StartMove(path));
            Assert.False(actor.StopMove(new ObjectPosition(map, map.Cells[50])));
            Assert.True(actor.IsMoving());

            var client = new RecordingWorldClient();
            var character = new Character(
                new CharacterRecord { Id = 1, Name = "test" },
                client);
            SetPosition(character, new ObjectPosition(map, map.Cells[0]));
            client.Character = character;
            ForceMovingState(character, path);

            ContextHandler.HandleGameMapMovementRequestMessage(
                client,
                new GameMapMovementRequestMessage(new short[] { 0 }, map.Id));

            Assert.False(character.IsMoving());
            Assert.True(character.CanMove());
        }

        [Fact]
        public void MovementRequest_WhileAlreadyMoving_ClearsMovingStateSoPlayerCanMoveAgain()
        {
            var map = CreateOpenMap();
            var client = new RecordingWorldClient();
            var character = new Character(
                new CharacterRecord { Id = 1, Name = "test" },
                client);
            SetPosition(character, new ObjectPosition(map, map.Cells[0]));
            client.Character = character;

            var path = new Path(map, new[] { map.Cells[0], map.Cells[1], map.Cells[2] });
            ForceMovingState(character, path);

            Assert.False(character.CanMove());

            ContextHandler.HandleGameMapMovementRequestMessage(
                client,
                new GameMapMovementRequestMessage(new short[] { 0 }, map.Id));

            Assert.Contains(client.Sent, message => message is GameMapNoMovementMessage);
            Assert.False(character.IsMoving());
            Assert.True(character.CanMove());
        }

        [Fact]
        public void MovementRequest_WithNonNpcDialog_ClosesDialogLikeStartMoveWould()
        {
            var map = CreateOpenMap();
            var client = new RecordingWorldClient();
            var character = new HarnessCharacter(client, map, map.Cells[0]);
            client.Character = character;

            var dialog = new FakeNonNpcDialog(character);
            character.SetDialog(dialog);

            Assert.True(character.IsDialoging());
            Assert.False(character.IsTalkingWithNpc());
            Assert.False(character.CanMove());

            ContextHandler.HandleGameMapMovementRequestMessage(
                client,
                new GameMapMovementRequestMessage(new short[] { 0 }, map.Id));

            Assert.True(dialog.CloseCount >= 1);
            Assert.False(character.IsDialoging());
            Assert.True(character.StartMoveCalled);
        }

        private static void ForceMovingState(ContextActor actor, Path path)
        {
            var movingField = typeof(ContextActor).GetField(
                "m_isMoving",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(movingField);
            movingField.SetValue(actor, true);

            var movementPathProperty = typeof(ContextActor).GetProperty(
                nameof(ContextActor.MovementPath),
                BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(movementPathProperty);
            movementPathProperty.SetValue(actor, path, null);

            Assert.True(actor.IsMoving());
        }

        private static void SetPosition(Character character, ObjectPosition position)
        {
            var positionProperty = typeof(ContextActor).GetProperty(
                nameof(ContextActor.Position),
                BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(positionProperty);
            positionProperty.SetValue(character, position);
        }

        private static Map CreateOpenMap()
        {
            var cells = Enumerable.Range(0, (int)MapPoint.MapSize)
                .Select(id => new Cell(9)
                {
                    Id = (short)id,
                    LosMov = 0,
                    MapChangeData = 0,
                })
                .ToArray();

            var rawCells = new byte[cells.Length * Cell.StructSize];
            for (var i = 0; i < cells.Length; i++)
                System.Array.Copy(cells[i].Serialize(), 0, rawCells, i * Cell.StructSize, Cell.StructSize);

            var record = new MapRecord
            {
                Id = 1,
                Version = 9,
                TopNeighbourId = -1,
                BottomNeighbourId = -1,
                LeftNeighbourId = -1,
                RightNeighbourId = -1,
                ClientTopNeighbourId = -1,
                ClientBottomNeighbourId = -1,
                ClientLeftNeighbourId = -1,
                ClientRightNeighbourId = -1,
                CompressedCells = ZipHelper.Compress(rawCells),
            };

            return new Map(record);
        }

        private sealed class TestContextActor : ContextActor
        {
            public TestContextActor(Map map, Cell cell)
            {
                Id = 1;
                Position = new ObjectPosition(map, cell);
            }
        }

        private sealed class HarnessCharacter : Character
        {
            public HarnessCharacter(WorldClient client, Map map, Cell cell)
                : base(new CharacterRecord { Id = 1, Name = "test" }, client)
            {
                SetPosition(this, new ObjectPosition(map, cell));
            }

            public bool StartMoveCalled { get; private set; }

            public override bool StartMove(Path movementPath)
            {
                StartMoveCalled = true;
                LeaveDialog();
                return false;
            }
        }

        private sealed class FakeNonNpcDialog : IDialog
        {
            private readonly Character m_character;

            public FakeNonNpcDialog(Character character)
            {
                m_character = character;
            }

            public int CloseCount { get; private set; }

            public DialogTypeEnum DialogType => DialogTypeEnum.DIALOG_TELEPORTER;

            public void Close()
            {
                CloseCount++;
                m_character.CloseDialog(this);
            }
        }

        private sealed class RecordingWorldClient : WorldClient
        {
            public RecordingWorldClient()
                : base("test")
            {
            }

            public List<Message> Sent { get; } = new List<Message>();

            public override void Send(Message message)
            {
                Sent.Add(message);
            }
        }
    }
}

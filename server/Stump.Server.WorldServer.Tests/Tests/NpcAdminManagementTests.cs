using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Commands.Commands;
using Stump.Server.WorldServer.Database.Npcs;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class NpcAdminManagementTests
    {
        [Fact]
        public void NpcAdminCommands_KeepExpectedSyntaxAndAdministratorProtection()
        {
            AssertCommand<NpcCreateCommand>("create");
            AssertCommand<NpcMoveHereCommand>("movehere");
            AssertCommand<NpcDeleteCommand>("delete");
        }

        [Theory]
        [InlineData(RoleEnum.Player)]
        [InlineData(RoleEnum.Moderator)]
        [InlineData(RoleEnum.GameMaster)]
        public void NonAdministrators_CannotCreateDeleteOrMoveNpc(RoleEnum role)
        {
            var spawn = new NpcSpawn();
            var addCalled = false;
            var spawnCalled = false;
            var deleteCalled = false;
            var unspawnCalled = false;
            var saveCalled = false;
            var moveCalled = false;

            string createError;
            var created = NpcAdminActions.TryCreate(role, spawn,
                ignored => addCalled = true,
                ignored => spawnCalled = true,
                out createError);

            string deleteError;
            var deleted = NpcAdminActions.TryDelete(role, spawn,
                ignored => deleteCalled = true,
                () => unspawnCalled = true,
                out deleteError);

            string moveError;
            var moved = NpcAdminActions.TryMove(role, spawn, 10, 20, DirectionsEnum.DIRECTION_SOUTH,
                ignored => saveCalled = true,
                () => moveCalled = true,
                out moveError);

            Assert.False(created);
            Assert.False(deleted);
            Assert.False(moved);
            Assert.Contains("Administrator", createError);
            Assert.Contains("Administrator", deleteError);
            Assert.Contains("Administrator", moveError);
            Assert.False(addCalled);
            Assert.False(spawnCalled);
            Assert.False(deleteCalled);
            Assert.False(unspawnCalled);
            Assert.False(saveCalled);
            Assert.False(moveCalled);
        }

        [Fact]
        public void Administrator_CreateNpc_PersistsSpawnThenAddsActor()
        {
            var spawn = new NpcSpawn
            {
                NpcId = 123,
                MapId = 10,
                CellId = 20,
                Direction = DirectionsEnum.DIRECTION_SOUTH
            };
            var calls = "";

            string error;
            var result = NpcAdminActions.TryCreate(RoleEnum.Administrator, spawn,
                added =>
                {
                    Assert.Same(spawn, added);
                    calls += "database;";
                },
                added =>
                {
                    Assert.Same(spawn, added);
                    calls += "map;";
                },
                out error);

            Assert.True(result);
            Assert.Null(error);
            Assert.Equal("database;map;", calls);
        }

        [Fact]
        public void Administrator_CreateNpc_SurvivesSpawnReload()
        {
            var spawn = new NpcSpawn
            {
                Id = 42,
                NpcId = 123,
                MapId = 10,
                CellId = 20,
                Direction = DirectionsEnum.DIRECTION_SOUTH
            };
            var persistedSpawns = new Dictionary<uint, NpcSpawn>();

            string error;
            var result = NpcAdminActions.TryCreate(RoleEnum.Administrator, spawn,
                added => persistedSpawns[added.Id] = CopySpawn(added),
                ignored => { },
                out error);

            var reloaded = CopySpawn(persistedSpawns[spawn.Id]);

            Assert.True(result);
            Assert.Null(error);
            Assert.Equal(123, reloaded.NpcId);
            Assert.Equal(10, reloaded.MapId);
            Assert.Equal(20, reloaded.CellId);
            Assert.Equal(DirectionsEnum.DIRECTION_SOUTH, reloaded.Direction);
        }

        [Fact]
        public void Administrator_DeleteNpc_RemovesSpawnThenActor()
        {
            var spawn = new NpcSpawn { Id = 42 };
            var calls = "";

            string error;
            var result = NpcAdminActions.TryDelete(RoleEnum.Administrator, spawn,
                removed =>
                {
                    Assert.Same(spawn, removed);
                    calls += "database;";
                },
                () => calls += "map;",
                out error);

            Assert.True(result);
            Assert.Null(error);
            Assert.Equal("database;map;", calls);
        }

        [Fact]
        public void Administrator_MoveNpc_UpdatesAndSavesSpawnThenMovesActor()
        {
            var spawn = new NpcSpawn
            {
                MapId = 1,
                CellId = 2,
                Direction = DirectionsEnum.DIRECTION_NORTH
            };
            var calls = "";

            string error;
            var result = NpcAdminActions.TryMove(RoleEnum.Administrator, spawn, 10, 20,
                DirectionsEnum.DIRECTION_SOUTH,
                saved =>
                {
                    Assert.Same(spawn, saved);
                    calls += "database;";
                },
                () => calls += "map;",
                out error);

            Assert.True(result);
            Assert.Null(error);
            Assert.Equal(10, spawn.MapId);
            Assert.Equal(20, spawn.CellId);
            Assert.Equal(DirectionsEnum.DIRECTION_SOUTH, spawn.Direction);
            Assert.Equal("database;map;", calls);
        }

        [Fact]
        public void Administrator_MoveNpc_SurvivesSpawnReload()
        {
            var spawn = new NpcSpawn { Id = 42, MapId = 1, CellId = 2 };
            var persistedSpawns = new Dictionary<uint, NpcSpawn>();

            string error;
            var result = NpcAdminActions.TryMove(RoleEnum.Administrator, spawn, 10, 20,
                DirectionsEnum.DIRECTION_SOUTH,
                saved => persistedSpawns[saved.Id] = CopySpawn(saved),
                () => { },
                out error);

            var reloaded = CopySpawn(persistedSpawns[spawn.Id]);

            Assert.True(result);
            Assert.Null(error);
            Assert.Equal(10, reloaded.MapId);
            Assert.Equal(20, reloaded.CellId);
            Assert.Equal(DirectionsEnum.DIRECTION_SOUTH, reloaded.Direction);
        }

        [Fact]
        public void Administrator_DeleteNpc_RemainsAbsentAfterSpawnReload()
        {
            var spawn = new NpcSpawn { Id = 42, MapId = 1, CellId = 2 };
            var persistedSpawns = new Dictionary<uint, NpcSpawn>
            {
                [spawn.Id] = CopySpawn(spawn)
            };

            string error;
            var result = NpcAdminActions.TryDelete(RoleEnum.Administrator, spawn,
                deleted => persistedSpawns.Remove(deleted.Id),
                () => { },
                out error);

            var reloadedSpawns = new Dictionary<uint, NpcSpawn>(persistedSpawns);

            Assert.True(result);
            Assert.Null(error);
            Assert.DoesNotContain(spawn.Id, reloadedSpawns.Keys);
        }

        [Fact]
        public void WorldRestart_ReloadsNpcSpawnsFromPersistentTable()
        {
            Assert.Equal("SELECT * FROM npcs_spawns", NpcSpawnRelator.FetchQuery);
        }

        private static NpcSpawn CopySpawn(NpcSpawn spawn)
        {
            return new NpcSpawn
            {
                Id = spawn.Id,
                NpcId = spawn.NpcId,
                MapId = spawn.MapId,
                CellId = spawn.CellId,
                Direction = spawn.Direction
            };
        }

        private static void AssertCommand<TCommand>(string alias)
            where TCommand : Stump.Server.BaseServer.Commands.SubCommand, new()
        {
            var command = new TCommand();

            Assert.Contains(alias, command.Aliases);
            Assert.Equal(RoleEnum.Administrator, command.RequiredRole);
            Assert.Equal(typeof(NpcsCommands), command.ParentCommandType);
        }
    }
}

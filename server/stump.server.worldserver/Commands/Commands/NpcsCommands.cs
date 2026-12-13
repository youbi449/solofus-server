using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class NpcsCommands : SubCommandContainer
    {
        public NpcsCommands()
        {
            Aliases = new[] { "npcs" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Manage npcs";
        }
    }

    public class NpcSpawnCommand : SubCommand
    {
        public NpcSpawnCommand()
        {
            Aliases = new[] { "spawn" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Spawn a npc on the current location";
            ParentCommandType = typeof(NpcsCommands);
            AddParameter("npc", "npc", "Npc Template id", converter: ParametersConverter.NpcTemplateConverter);
            AddParameter("map", "map", "Map id", isOptional: true, converter:ParametersConverter.MapConverter);
            AddParameter<short>("cell", "cell", "Cell id", isOptional:true);
            AddParameter("direction", "dir", "Direction", isOptional:true, converter: ParametersConverter.GetEnumConverter<DirectionsEnum>());
        }


        public override void Execute(TriggerBase trigger)
        {
            var template = trigger.Get<NpcTemplate>("npc");
            ObjectPosition position = null;

            if (trigger.IsArgumentDefined("map") && trigger.IsArgumentDefined("cell") && trigger.IsArgumentDefined("direction"))
            {
                var map = trigger.Get<Map>("map");
                var cell = trigger.Get<short>("cell");
                var direction = trigger.Get<DirectionsEnum>("direction");

                position = new ObjectPosition(map, cell, direction);
            }
            else if (trigger is GameTrigger)
            {
                position = ( trigger as GameTrigger ).Character.Position;
            }

            if (position == null)
            {
                trigger.ReplyError("Position of npc is not defined");
                return;
            }

            var npc = position.Map.SpawnNpc(template, position, template.Look);

            trigger.Reply("Npc {0} spawned", npc.Id);
        }
    }

    public class NpcUnSpawnCommand : SubCommand
    {
        public NpcUnSpawnCommand()
        {
            Aliases = new[] { "unspawn" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Unspawn the npc by the given contextual id";
            ParentCommandType = typeof(NpcsCommands);
            AddParameter<short>("npcid", "npc", "Npc Contextual id");
            AddParameter("map", "map", "Npc Map", isOptional: true, converter: ParametersConverter.MapConverter);
        }

        public override void Execute(TriggerBase trigger)
        {
            var npcId = trigger.Get<short>("npcid");

            if (trigger.IsArgumentDefined("map"))
            {
                trigger.Get<Map>("map").UnSpawnNpc(npcId);
            }
            else if (trigger is GameTrigger)
            {
                ( trigger as GameTrigger ).Character.Map.UnSpawnNpc(npcId);
            }
            else
            {
                trigger.ReplyError("Npc Map must be defined !");
                return;
            }

            trigger.Reply("Npc {0} unspawned", npcId);
        }
    }

    public static class NpcAdminActions
    {
        public static bool TryCreate(RoleEnum role, NpcSpawn spawn, Action<NpcSpawn> addSpawn,
            Action<NpcSpawn> spawnActor, out string error)
        {
            if (role < RoleEnum.Administrator)
            {
                error = "Administrator rights are required.";
                return false;
            }

            if (spawn == null)
            {
                error = "The npc spawn is not defined.";
                return false;
            }

            addSpawn(spawn);
            spawnActor(spawn);
            error = null;
            return true;
        }

        public static bool TryDelete(RoleEnum role, NpcSpawn spawn, Action<NpcSpawn> removeSpawn,
            Action unspawnActor, out string error)
        {
            if (role < RoleEnum.Administrator)
            {
                error = "Administrator rights are required.";
                return false;
            }

            if (spawn == null)
            {
                error = "This npc has no persistent spawn.";
                return false;
            }

            removeSpawn(spawn);
            unspawnActor();
            error = null;
            return true;
        }

        public static bool TryMove(RoleEnum role, NpcSpawn spawn, int mapId, int cellId,
            DirectionsEnum direction, Action<NpcSpawn> saveSpawn, Action moveActor, out string error)
        {
            if (role < RoleEnum.Administrator)
            {
                error = "Administrator rights are required.";
                return false;
            }

            if (spawn == null)
            {
                error = "This npc has no persistent spawn.";
                return false;
            }

            spawn.MapId = mapId;
            spawn.CellId = cellId;
            spawn.Direction = direction;
            saveSpawn(spawn);
            moveActor();
            error = null;
            return true;
        }
    }

    public class NpcCreateCommand : SubCommand
    {
        public NpcCreateCommand()
        {
            Aliases = new[] { "create" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Create a persistent npc on the administrator current cell";
            ParentCommandType = typeof(NpcsCommands);
            AddParameter("npc", "npc", "Npc template id", converter: ParametersConverter.NpcTemplateConverter);
        }

        public override void Execute(TriggerBase trigger)
        {
            var gameTrigger = trigger as GameTrigger;
            if (gameTrigger == null)
            {
                trigger.ReplyError("This command must be used in game.");
                return;
            }

            var character = gameTrigger.Character;
            var template = trigger.Get<NpcTemplate>("npc");
            var spawn = new NpcSpawn
            {
                Template = template,
                MapId = character.Map.Id,
                CellId = character.Cell.Id,
                Direction = character.Direction,
                Look = template.Look
            };

            Npc npc = null;
            string error;
            if (!NpcAdminActions.TryCreate(trigger.UserRole, spawn,
                    NpcManager.Instance.AddNpcSpawn,
                    persistentSpawn => npc = character.Map.SpawnNpc(persistentSpawn),
                    out error))
            {
                trigger.ReplyError(error);
                return;
            }

            trigger.Reply("Npc {0} created from template {1}.", npc.Id, template.Id);
        }
    }

    public class NpcDeleteCommand : SubCommand
    {
        public NpcDeleteCommand()
        {
            Aliases = new[] { "delete" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Delete a persistent npc by its contextual id";
            ParentCommandType = typeof(NpcsCommands);
            AddParameter<int>("npcid", "npc", "Npc contextual id");
        }

        public override void Execute(TriggerBase trigger)
        {
            var gameTrigger = trigger as GameTrigger;
            if (gameTrigger == null)
            {
                trigger.ReplyError("This command must be used in game.");
                return;
            }

            var map = gameTrigger.Character.Map;
            var npc = map.GetActor<Npc>(trigger.Get<int>("npcid"));
            if (npc == null)
            {
                trigger.ReplyError("Npc not found on the current map.");
                return;
            }

            string error;
            if (!NpcAdminActions.TryDelete(trigger.UserRole, npc.Spawn,
                    NpcManager.Instance.RemoveNpcSpawn,
                    () => map.UnSpawnNpc(npc),
                    out error))
            {
                trigger.ReplyError(error);
                return;
            }

            trigger.Reply("Npc {0} deleted.", npc.Id);
        }
    }

    public class NpcMoveHereCommand : SubCommand
    {
        public NpcMoveHereCommand()
        {
            Aliases = new[] { "movehere" };
            RequiredRole = RoleEnum.Administrator;
            Description = "Move a persistent npc to the administrator current cell";
            ParentCommandType = typeof(NpcsCommands);
            AddParameter<int>("npcid", "npc", "Npc contextual id");
        }

        public override void Execute(TriggerBase trigger)
        {
            var gameTrigger = trigger as GameTrigger;
            if (gameTrigger == null)
            {
                trigger.ReplyError("This command must be used in game.");
                return;
            }

            var character = gameTrigger.Character;
            var map = character.Map;
            var npc = map.GetActor<Npc>(trigger.Get<int>("npcid"));
            if (npc == null)
            {
                trigger.ReplyError("Npc not found on the current map.");
                return;
            }

            var destination = new ObjectPosition(map, character.Cell, character.Direction);
            string error;
            if (!NpcAdminActions.TryMove(trigger.UserRole, npc.Spawn, map.Id, character.Cell.Id,
                    character.Direction,
                    spawn => WorldServer.Instance.DBAccessor.Database.Update(spawn),
                    () => npc.MoveInstant(destination),
                    out error))
            {
                trigger.ReplyError(error);
                return;
            }

            trigger.Reply("Npc {0} moved to cell {1}.", npc.Id, character.Cell.Id);
        }
    }
}

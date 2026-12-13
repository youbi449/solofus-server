using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Restores Feldz Paffe's mine cart: payment, ambush, then a random mine on victory.
    /// </summary>
    public sealed class MineCartReplyParser : IReplyParser
    {
        public const int IntermediateMapId = 97255965;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random Random = new Random();
        private static readonly object RandomLock = new object();

        public static bool IsOrphanedTravel(int mapId, bool canReconnectToFight)
        {
            return mapId == IntermediateMapId && !canReconnectToFight;
        }

        public bool CanParse(JObject actionJson)
        {
            return string.Equals(actionJson?["type"]?.ToString(), "mine_cart", StringComparison.OrdinalIgnoreCase);
        }

        public static int[] FilterAvailableDestinationIds(IEnumerable<int> configuredMapIds, Func<int, bool> mapExists)
        {
            if (configuredMapIds == null || mapExists == null)
                return new int[0];

            return configuredMapIds
                .Where(mapId => mapId > 0 && mapExists(mapId))
                .Distinct()
                .ToArray();
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
                return;

            try
            {
                var intermediateMapId = ReadPositiveInt(actionJson, "intermediateMapId");
                var intermediateCellId = ReadNonNegativeInt(actionJson, "intermediateCellId", 300);
                var monsterId = ReadPositiveInt(actionJson, "monsterId");
                var monsterGrade = ReadPositiveInt(actionJson, "monsterGrade");
                var monsterCount = ReadPositiveInt(actionJson, "monsterCount");
                var kamasCost = ReadNonNegativeInt(actionJson, "kamasCost", 0);
                var configuredDestinations = (actionJson["destinationMapIds"] as JArray)?
                    .Values<int>()
                    .ToArray() ?? new int[0];

                if (intermediateMapId <= 0 || monsterId <= 0 || monsterGrade <= 0 || monsterCount <= 0 || configuredDestinations.Length == 0)
                {
                    ReplyParserLogger.LogValidationFailure("mine_cart", "Configuration incomplete", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var intermediateMap = World.Instance.GetMap(intermediateMapId);
                var destinations = FilterAvailableDestinationIds(configuredDestinations, mapId => World.Instance.GetMap(mapId) != null);
                if (intermediateMap == null || destinations.Length == 0)
                {
                    character.SendServerMessage("Le chariot est indisponible pour le moment.", Color.OrangeRed);
                    ReplyParserLogger.LogValidationFailure("mine_cart", "Intermediate map or destinations unavailable", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (character.Inventory.Kamas < (ulong)kamasCost)
                {
                    character.SendServerMessage($"Il faut {kamasCost} kamas pour prendre le chariot.", Color.OrangeRed);
                    dialog.Close();
                    return;
                }

                var sourceMapId = character.Map.Id;
                var targetCell = intermediateMap.GetCell(intermediateCellId);
                if (targetCell == null || !targetCell.Walkable)
                    targetCell = intermediateMap.GetRandomWalkableCell(cell => cell.Walkable);

                if (targetCell == null)
                {
                    character.SendServerMessage("Le chariot est indisponible pour le moment.", Color.OrangeRed);
                    dialog.Close();
                    return;
                }

                dialog.Close();
                if (kamasCost > 0)
                    character.Inventory.SubKamas((uint)kamasCost);

                Action<ContextActor, ObjectPosition> teleported = null;
                teleported = (actor, position) =>
                {
                    character.Teleported -= teleported;
                    if (position?.Map?.Id != intermediateMapId)
                        return;

                    StartAmbush(character, monsterId, monsterGrade, monsterCount, sourceMapId, destinations);
                };

                character.Teleported += teleported;
                if (!character.Teleport(intermediateMap, targetCell))
                {
                    character.Teleported -= teleported;
                    if (kamasCost > 0)
                        character.Inventory.AddKamas((ulong)kamasCost);
                    character.SendServerMessage("Le chariot n'a pas pu partir.", Color.OrangeRed);
                    return;
                }

                ReplyParserLogger.LogSuccess("mine_cart", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("mine_cart", character, dialog, "Mine cart failed", ex, actionJson.ToString());
                dialog.Close();
            }
        }

        private static void StartAmbush(Character character, int monsterId, int monsterGrade, int monsterCount, int sourceMapId, int[] destinations)
        {
            var grade = Singleton<MonsterManager>.Instance.GetMonsterGrade(monsterId, monsterGrade);
            if (grade == null)
            {
                character.SendServerMessage("Les bandits sont introuvables.", Color.OrangeRed);
                Logger.Error("[MineCartReplyParser] Missing monster grade: monster={0}, grade={1}", monsterId, monsterGrade);
                return;
            }

            var fight = Singleton<FightManager>.Instance.CreatePvMFight(character.Map);
            var characterFighter = character.CreateFighter(fight.ChallengersTeam);
            fight.ChallengersTeam.AddFighter(characterFighter);

            var position = new ObjectPosition(character.Map, character.Cell, DirectionsEnum.DIRECTION_SOUTH_EAST);
            var group = new MonsterGroup(0, position);
            for (var i = 0; i < monsterCount; i++)
            {
                var monster = new Monster(grade, group);
                fight.DefendersTeam.AddFighter(new MonsterFighter(fight.DefendersTeam, monster));
            }

            Character.CharacterFightEndedHandler fightEnded = null;
            fightEnded = (endedCharacter, fighter) =>
            {
                endedCharacter.FightEnded -= fightEnded;
                if (fight.Draw || fight.Winners != fighter.Team)
                    return;

                var candidates = destinations.Where(mapId => mapId != sourceMapId).ToArray();
                if (candidates.Length == 0)
                    candidates = destinations;

                int destinationMapId;
                lock (RandomLock)
                    destinationMapId = candidates[Random.Next(candidates.Length)];

                var destinationMap = World.Instance.GetMap(destinationMapId);
                var destinationCell = destinationMap?.GetRandomWalkableCell(cell => cell.Walkable);
                if (destinationMap == null || destinationCell == null)
                    return;

                endedCharacter.NextMap = destinationMap;
                endedCharacter.Cell = destinationCell;
                endedCharacter.Direction = DirectionsEnum.DIRECTION_SOUTH_EAST;
                Logger.Info("[MineCartReplyParser] Character {0} won the ambush and travels to mine map {1}", endedCharacter.Name, destinationMapId);
            };

            character.FightEnded += fightEnded;
            fight.StartPlacement();
            ContextHandler.HandleGameFightJoinRequestMessage(
                character.Client,
                new GameFightJoinRequestMessage(character.Fighter.Id, (ushort)fight.Id));
            character.SaveLater();
        }

        private static int ReadPositiveInt(JObject json, string propertyName)
        {
            return int.TryParse(json[propertyName]?.ToString(), out var value) && value > 0 ? value : 0;
        }

        private static int ReadNonNegativeInt(JObject json, string propertyName, int defaultValue)
        {
            return json[propertyName] == null
                ? defaultValue
                : int.TryParse(json[propertyName].ToString(), out var value) && value >= 0 ? value : -1;
        }
    }
}

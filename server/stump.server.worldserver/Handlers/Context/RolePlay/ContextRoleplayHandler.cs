using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Paddocks;
using Stump.Server.WorldServer.Game.Arena;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Database.Npcs.Replies;
using Stump.Server.WorldServer.Game.Maps.Cells;
using System;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Services;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Handlers.Context.RolePlay
{
    public partial class ContextRoleplayHandler : WorldHandlerContainer
    {
        [WorldHandler(ChangeMapMessage.Id)]
        public static void HandleChangeMapMessage(WorldClient client, ChangeMapMessage message)
        {
            var neighbourState = client.Character.Map.GetClientMapRelativePosition((int)message.MapId);
            var scrollAction = WorldMapScrollActionManager.Instance.GetWorldMapScroll(client.Character.Map);
            var logger = NLog.LogManager.GetLogger("ContextRoleplayHandler");

            if (scrollAction != null)
            {
                Map newDestination = null;
                if (neighbourState == MapNeighbour.Top && scrollAction.TopMapId != 0)
                    newDestination = World.Instance.GetMap(scrollAction.TopMapId);
                if (neighbourState == MapNeighbour.Bottom && scrollAction.BottomMapId != 0)
                    newDestination = World.Instance.GetMap(scrollAction.BottomMapId);
                if (neighbourState == MapNeighbour.Left && scrollAction.LeftMapId != 0)
                    newDestination = World.Instance.GetMap(scrollAction.LeftMapId);
                if (neighbourState == MapNeighbour.Right && scrollAction.RightMapId != 0)
                    newDestination = World.Instance.GetMap(scrollAction.RightMapId);

                if (newDestination != null)
                {
                    if (!client.Character.Teleport(newDestination, neighbourState))
                        ResyncRejectedMapChange(client, message.MapId, neighbourState, "scroll teleport failed", logger);
                    return;
                }
            }

            if (neighbourState == MapNeighbour.None)
            {
                ResyncRejectedMapChange(client, message.MapId, neighbourState, "requested map is not a client neighbour", logger);
                return;
            }

            if (!IsMapChangeAllowed(client.Character.Position.Cell, neighbourState))
            {
                ResyncRejectedMapChange(client, message.MapId, neighbourState, "current cell does not allow this map-change direction", logger);
                return;
            }

            if (!client.Character.Teleport(neighbourState))
                ResyncRejectedMapChange(client, message.MapId, neighbourState, "teleport failed", logger);
        }

        private static bool IsMapChangeAllowed(Cell cell, MapNeighbour neighbour)
        {
            if (cell == null)
                return false;

            var mapChangeData = cell.MapChangeData;
            var point = new MapPoint(cell.Id);
            const int mapWidth = (int)MapPoint.MapWidth;
            const int mapSize = (int)MapPoint.MapSize;

            switch (neighbour)
            {
                case MapNeighbour.Right:
                    return (mapChangeData & 1) != 0 ||
                           IsRightBorderCell(cell.Id) && ((mapChangeData & 2) != 0 || (mapChangeData & 0x80) != 0);
                case MapNeighbour.Bottom:
                    return (mapChangeData & 4) != 0 ||
                           cell.Id >= mapSize - mapWidth && ((mapChangeData & 2) != 0 || (mapChangeData & 8) != 0);
                case MapNeighbour.Left:
                    return (mapChangeData & 0x10) != 0 ||
                           point.X == -point.Y && ((mapChangeData & 8) != 0 || (mapChangeData & 0x20) != 0);
                case MapNeighbour.Top:
                    return (mapChangeData & 0x40) != 0 ||
                           cell.Id < mapWidth && ((mapChangeData & 0x20) != 0 || (mapChangeData & 0x80) != 0);
                default:
                    return false;
            }
        }

        private static bool IsRightBorderCell(short cellId)
        {
            return (cellId + 1) % ((int)MapPoint.MapWidth * 2) == 0;
        }

        private static void ResyncRejectedMapChange(WorldClient client, double requestedMapId, MapNeighbour neighbour, string reason, NLog.Logger logger)
        {
            var character = client.Character;

            logger.Warn("[ChangeMap] Rejected map change for {0}: currentMap={1}, requestedMap={2}, cell={3}, mapChangeData={4}, neighbour={5}, reason={6}. Resyncing client.",
                character.Name,
                character.Map != null ? character.Map.Id : 0,
                requestedMapId,
                character.Position != null && character.Position.Cell != null ? character.Position.Cell.Id : (short)-1,
                character.Position != null && character.Position.Cell != null ? character.Position.Cell.MapChangeData : (byte)0,
                neighbour,
                reason);

            ContextHandler.SendGameMapNoMovementMessage(client, (short)character.Position.Point.X, (short)character.Position.Point.Y);
            SendCurrentMapMessage(client, character.Map.Id);
        }

        [WorldHandler(MapInformationsRequestMessage.Id)]
        public static void HandleMapInformationsRequestMessage(WorldClient client, MapInformationsRequestMessage message)
        {
            var mapLogger = NLog.LogManager.GetLogger("ContextRoleplayHandler");
            mapLogger.Info("[MAP-273] MapInformationsRequest map={0} char={1}",
                message.MapId,
                client.Character != null ? client.Character.Name : "<null>");
            SendMapComplementaryInformationsDataMessage(client);

            var objectItems = client.Character.Map.GetObjectItems();
            if (client.Character.Map.Id == ArenaManager.KolizeumMapId)
            {
                var arenaCount = ArenaManager.Instance.Arenas_1vs1.Sum(x => x.Value.Map.GetFightCount()) +
                                 ArenaManager.Instance.Arenas_3vs3.Sum(x => x.Value.Map.GetFightCount());

                if (arenaCount > 0)
                    SendMapFightCountMessage(client, (short)arenaCount);
            }
            else if (client.Character.Map.GetFightCount() > 0)
                SendMapFightCountMessage(client, client.Character.Map.GetFightCount());

            if (!client.Connected)
                return;

            foreach (var objectItem in objectItems.ToArray())
                SendObjectGroundAddedMessage(client, objectItem);

            var paddock = PaddockManager.Instance.GetPaddockByMap((int)message.MapId);
            if (paddock != null)
                client.Send(paddock.GetPaddockPropertiesMessage());

            var skills = client.Character.Map.GetInteractiveObjects().SelectMany(x => x.GetSkills().Where(y => (y is SkillCraft || y is SkillRuneCraft) && y.IsEnabled(client.Character)).Select(y => y.SkillTemplate)).Distinct();

            SendJobMultiCraftAvailableSkillsMessage(client, client.Character, skills, true);
        }

        [WorldHandler(AnomalySubareaInformationRequestMessage.Id)]
        public static void HandleAnomalySubareaInformationRequestMessage(WorldClient client, AnomalySubareaInformationRequestMessage message)
        {
            client.Send(new AnomalySubareaInformationResponseMessage(new AnomalySubareaInformation[0]));
        }

        [WorldHandler(MapRunningFightListRequestMessage.Id)]
        public static void HandleMapRunningFightListRequestMessage(WorldClient client, MapRunningFightListRequestMessage message)
        {
            if (client.Character.Map.Id == ArenaManager.KolizeumMapId)
                SendMapRunningFightListMessage(client, ArenaManager.Instance.Arenas_1vs1.SelectMany(x => x.Value.Map.Fights).
                                               Concat(ArenaManager.Instance.Arenas_3vs3.SelectMany(x => x.Value.Map.Fights)),
                                               client.Character);
            else
                SendMapRunningFightListMessage(client, client.Character.Map.Fights, client.Character);
        }

        [WorldHandler(GuidedModeReturnRequestMessage.Id)]
        public static void HandleGuidedModeReturnRequestMessage(WorldClient client, GuidedModeReturnRequestMessage message)
        {
            var map = World.Instance.GetMap(152305664);
            client.Character.Teleport(map, map.GetCell(342));
        }

        [WorldHandler(GuidedModeQuitRequestMessage.Id)]
        public static void HandleGuidedModeQuitRequestMessage(WorldClient client, GuidedModeQuitRequestMessage message)
        {
            var map = World.Instance.GetMap(153092354);
            client.Character.Teleport(map, map.GetCell(328));
        }

        [WorldHandler(MapRunningFightDetailsRequestMessage.Id)]
        public static void HandleMapRunningFightDetailsRequestMessage(WorldClient client, MapRunningFightDetailsRequestMessage message)
        {
            var fight = FightManager.Instance.GetFight(message.FightId);

            if (fight == null || (fight.Map != client.Character.Map && client.Character.Map.Id != ArenaManager.KolizeumMapId))
                return;

            SendMapRunningFightDetailsMessage(client, fight);
        }

        [WorldHandler(GameRolePlayFreeSoulRequestMessage.Id)]
        public static void HandleGameRoleplayFreeSoulRequestMessage(WorldClient client, GameRolePlayFreeSoulRequestMessage message)
        {
            client.Character.FreeSoul();
        }

        public static void SendMapRunningFightListMessage(IPacketReceiver client, IEnumerable<IFight> fights, Character character)
        {
            client.Send(new MapRunningFightListMessage(fights.Select(entry => entry.GetFightExternalInformations(character)).ToArray()));
        }

        public static void SendMapRunningFightDetailsMessage(IPacketReceiver client, IFight fight)
        {
            var redFighters = fight.ChallengersTeam.GetAllFighters(x => !(x is SummonedFighter) && !(x is SummonedBomb)).ToArray();
            var blueFighters = fight.DefendersTeam.GetAllFighters(x => !(x is SummonedFighter) && !(x is SummonedBomb)).ToArray();

            var partiesName = fight.GetPartiesName().ToArray();

            if (partiesName.Length > 0)
            {
                client.Send(new MapRunningFightDetailsExtendedMessage(
                    (ushort)fight.Id,
                    redFighters.Select(entry => entry.GetGameFightFighterLightInformations()).ToArray(),
                    blueFighters.Select(entry => entry.GetGameFightFighterLightInformations()).ToArray(),
                    partiesName));
            }
            else
            {
                client.Send(new MapRunningFightDetailsMessage(
                    (ushort)fight.Id,
                    redFighters.Select(entry => entry.GetGameFightFighterLightInformations()).ToArray(),
                    blueFighters.Select(entry => entry.GetGameFightFighterLightInformations()).ToArray()));
            }
        }

        public static void SendCurrentMapMessage(IPacketReceiver client, int mapId)
        {
            // todo
            client.Send(new CurrentMapMessage(mapId));
        }

        public static void SendMapFightCountMessage(IPacketReceiver client, short fightsCount)
        {
            client.Send(new MapFightCountMessage((ushort)fightsCount));
        }

        public static void SendMapComplementaryInformationsDataMessage(WorldClient client)
        {
            var logger = NLog.LogManager.GetLogger("ContextRoleplayHandler");
            MapComplementaryInformationsDataMessage cm;
            try
            {
                logger.Info("[MAP-273] complementary begin map={0}", client.Character.Map.Id);
                cm = client.Character.Map.GetMapComplementaryInformationsDataMessage(client.Character);
                logger.Info("[MAP-273] complementary built {0} actors={1}",
                    cm.GetType().Name,
                    cm.Actors != null ? cm.Actors.Length : 0);
                client.Send(cm);
                logger.Info("[MAP-273] complementary sent");
            }
            catch (Exception ex)
            {
                logger.Error(ex, "[MAP-273] complementary failed map={0}",
                    client.Character != null && client.Character.Map != null ? client.Character.Map.Id : 0);
                throw;
            }

            HarvestMapIndex.SendToClientIfNeeded(client);

            // SOLOFUS: Send NPC overlays for all NPCs on the map
            var npcs = client.Character.Map.GetActors<Npc>().Select(x => x.Template).Distinct().ToArray();

            // DEBUG: Log NPCs on map for bounty board debugging
            var debugLogger = NLog.LogManager.GetLogger("ContextRoleplayHandler");
            debugLogger.Info("[BOUNTY-DEBUG] Map {0}: Found {1} NPCs. IDs: [{2}]",
                client.Character.Map.Id,
                npcs.Length,
                string.Join(", ", npcs.Select(n => n.Id.ToString())));

            if (npcs.Length > 0)
            {
                // logger.Info($"Sending NPC overlay for {npcs.Length} NPCs on map {client.Character.Map.Id}");
                ClientOverlayService.Instance.SendNpcOverlay(client, npcs);

                // SOLOFUS: Send Quest overlays for quests that can be started/completed on this map
                // This ensures the client has quest data for quest markers on NPCs
                var questsToSend = new HashSet<int>();
                var textIdsToSend = new HashSet<uint>();

                foreach (var npcTemplate in npcs)
                {
                    var profile = Game.Npcs.Profiles.NpcProfileCache.Instance.Get(npcTemplate.Id);
                    if (profile == null || profile.Scenes == null)
                        continue;

                    // Collect all quest IDs from quest scenes
                    foreach (var scene in profile.Scenes)
                    {
                        if (scene == null || !scene.IsEnabled || !scene.IsQuestScene || !scene.QuestId.HasValue)
                            continue;

                        questsToSend.Add(scene.QuestId.Value);
                    }
                }

                if (questsToSend.Count > 0)
                {
                    var questTemplates = new List<Database.Quests.QuestTemplate>();
                    foreach (var questId in questsToSend)
                    {
                        var questTemplate = Game.Quests.QuestManager.Instance.GetQuestTemplate(questId);
                        if (questTemplate != null)
                        {
                            questTemplates.Add(questTemplate);
                            if (questTemplate.NameId > 0)
                                textIdsToSend.Add((uint)questTemplate.NameId);
                        }
                    }

                    if (questTemplates.Count > 0)
                    {
                        ClientOverlayService.Instance.SendQuestOverlay(client, questTemplates);

                        if (textIdsToSend.Count > 0)
                            ClientOverlayService.Instance.SendI18nPairs(client, textIdsToSend);
                    }
                }
            }
            else
            {
                // logger.Info($"No NPCs found on map {client.Character.Map.Id} for overlay");
            }

            var monsterTemplates = client.Character.Map.GetActors<MonsterGroup>()
                .SelectMany(group => group.GetMonsters())
                .Where(monster => monster != null && monster.Template != null)
                .Select(monster => monster.Template)
                .GroupBy(monster => monster.Id)
                .Select(group => group.First())
                .ToArray();

            if (monsterTemplates.Length > 0)
                ClientOverlayService.Instance.SendMonsterOverlay(client, monsterTemplates);

            ScheduleInteractiveMapRefresh(client, client.Character.Map.Id);
            ScheduleBountyReputationOverlayRefresh(client, client.Character.Map.Id);

            // Trigger NPC behavior rules after map data is visible client-side
            // (mapEnter/say rules rely on NPC actor contextual IDs)
            NpcBehaviorRuleRuntime.Instance.ExecuteMapEnterRules(client.Character);

            if (cm is MapComplementaryInformationsDataInHavenBagMessage)
            {
                var havenbag = Game.HavenBags.HavenBagManager.Instance.GetHavenBagByOwner(client.Character.Record.HavenBagOwnerId);
                // Filter out invalid furniture (Id 0) to prevent client timeout
                var havenbagfurnitures = Game.HavenBags.HavenBagManager.Instance.GetHavenBagFurnitures()
                    .Where(x => x.HavenBagId == havenbag.HavenBagId && x.FurnitureId > 0)
                    .Select(v => v.HavenBagFurnitureInformation)
                    .ToArray();
                ContextHandler.SendHavenBagFurnituresMessage(client, havenbagfurnitures);
                ContextHandler.SendHavenBagPermissionsUpdateMessage(client, Game.HavenBags.HavenBagManager.Instance.GetHavenBagPermissions(havenbag.FriendsAllowed, havenbag.GuildAllowed));
            }
        }

        private static void ScheduleInteractiveMapRefresh(WorldClient client, int mapId)
        {
            var map = client.Character?.Map;
            if (map == null || !map.GetInteractiveObjects().Any())
                return;

            map.Area.CallDelayed(500, () => SendInteractiveMapRefreshIfStillOnMap(client, mapId));
            map.Area.CallDelayed(1500, () => SendInteractiveMapRefreshIfStillOnMap(client, mapId));
        }

        private static void ScheduleBountyReputationOverlayRefresh(WorldClient client, int mapId)
        {
            var map = client.Character?.Map;
            if (map == null)
                return;

            map.Area.CallDelayed(250, () => SendBountyReputationOverlayIfStillOnMap(client, mapId));
        }

        private static void SendBountyReputationOverlayIfStillOnMap(WorldClient client, int mapId)
        {
            if (client == null || !client.Connected)
                return;

            var character = client.Character;
            if (character == null || character.Map == null || character.Map.Id != mapId || character.Client != client)
                return;

            // Map entry only needs the current zone. The full all-zones payload is
            // reserved for explicit bounty UI actions because it blocks this area timer.
            BountyReputationService.SendCurrentZoneUiOverlay(client);
        }

        private static void SendInteractiveMapRefreshIfStillOnMap(WorldClient client, int mapId)
        {
            if (client == null || !client.Connected)
                return;

            var character = client.Character;
            if (character == null || character.Map == null || character.Map.Id != mapId || character.Client != client)
                return;

            var elements = character.Map.GetInteractiveObjects()
                .Where(entry => entry.CanBeSee(character))
                .Select(entry => entry.GetInteractiveElementWithBonus(character))
                .Where(entry => entry.EnabledSkills.Length > 0 || entry.DisabledSkills.Length > 0)
                .ToArray();

            if (elements.Length == 0)
                return;

            client.Send(new InteractiveMapUpdateMessage(elements));
        }

        public static void SendGameRolePlayShowActorMessage(IPacketReceiver client, Character character, RolePlayActor actor)
        {
            client.Send(new GameRolePlayShowActorMessage(actor.GetGameContextActorInformations(character) as GameRolePlayActorInformations));
        }

        public static void SendObjectGroundAddedMessage(IPacketReceiver client, WorldObjectItem objectItem)
        {
            client.Send(new ObjectGroundAddedMessage((ushort)objectItem.Cell.Id, (ushort)objectItem.Item.Id));
        }

        public static void SendObjectGroundRemovedMessage(IPacketReceiver client, WorldObjectItem objectItem)
        {
            client.Send(new ObjectGroundRemovedMessage((ushort)objectItem.Cell.Id));
        }

    }
}

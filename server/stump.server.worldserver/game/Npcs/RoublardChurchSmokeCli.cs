using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Triggers;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Shortcuts;
using Stump.Server.WorldServer.Game.Social;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Npcs
{
    /// <summary>
    /// Headless runtime/DB smoke for the Roublard church flow.
    ///
    /// Exercises the real server objects: NPC guard spawn, overlay dialog
    /// composition, the 'roublard_church_entry' reply action (500 kamas debit
    /// + teleport to the church interior), the cell 288 END_MOVE_ON trigger
    /// (teleport to the hidden passage 88081684/205), the MCID obstacle that
    /// makes cell 288 walkable for the client, and the decorative interactives
    /// (tree and stele have no skills, no door hitbox).
    ///
    /// It does not attach a live Dofus client.
    /// </summary>
    public static class RoublardChurchSmokeCli
    {
        private const int GuardTemplateId = 31906;
        private const int RepaireGuardTemplateId = 31907;
        private const int RepaireGuardSpawnId = 3203901;
        private const int AstrubReturnMapId = 188745735;
        private const int AstrubReturnCellId = 371;
        private const int TempleMapId = 67108864;
        private const int TempleCellId = 190;
        private const int GuardSpawnId = 3203900;
        private const int EntranceMapId = 188745735;
        private const int DoorCellId = 357;
        private const int InteriorMapId = 192414728;
        private const int InteriorCellId = 438;
        private const int PassageCellId = 288;
        private const int SecretMapId = 67373056;
        private const int SecretCellId = 205;
        private const int LegacySecretMapId = 88081684;
        private const int SteleCellId = 232;

        private const int TreeInteractiveSpawnId = 514611;
        private const int SteleInteractiveSpawnId = 515573;
        private const int PassageInteractiveSpawnId = 515317;
        private const int DoorHitboxElementId = 84071;

        private const int KamasStart = 1000;
        private const int KamasCost = 500;

        private const int SmokeCharacterId = 31724077;

        public static string RenderJson()
        {
            var stopwatch = Stopwatch.StartNew();
            var checks = new List<object>();
            var failures = new List<string>();

            try
            {
                Run(checks, failures);
            }
            catch (Exception ex)
            {
                failures.Add("smoke crashed: " + ex);
            }

            stopwatch.Stop();
            var verdict = failures.Count == 0 ? "pass" : "fail";
            var payload = new
            {
                feature = "roublard_church_flow",
                verdict,
                elapsedMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1),
                checks,
                failures,
                note = "Headless runtime/DB smoke. Validates the real NPC dialog reply action, kamas debit, teleports, cell trigger and client-facing obstacles/interactives without attaching a live Dofus client. The client-side D2P map data is verified separately (Tools/inspect_roublard_maps.js)."
            };
            return JsonConvert.SerializeObject(payload, Formatting.Indented);
        }

        private static void Run(List<object> checks, List<string> failures)
        {
            var entrance = World.Instance.GetMap(EntranceMapId);
            Check(checks, failures, entrance != null, "entrance map {0} exists", EntranceMapId);
            if (entrance == null)
                return;

            var interior = World.Instance.GetMap(InteriorMapId);
            Check(checks, failures, interior != null, "interior map {0} exists", InteriorMapId);
            if (interior == null)
                return;

            var secret = World.Instance.GetMap(SecretMapId);
            Check(checks, failures, secret != null, "secret passage map {0} exists", SecretMapId);
            if (secret == null)
                return;

            EnsureAreaRunning(entrance);
            EnsureAreaRunning(interior);
            EnsureAreaRunning(secret);

            // --- Guard NPC spawn -------------------------------------------------
            var spawn = NpcManager.Instance.GetOneNpcSpawn(entry => entry.Id == GuardSpawnId);
            Check(checks, failures, spawn != null, "guard npc spawn {0} exists", GuardSpawnId);
            if (spawn == null)
                return;

            Check(checks, failures, spawn.MapId == EntranceMapId,
                "guard npc spawn is on the exterior map (map={0}, cell={1})", spawn.MapId, spawn.CellId);
            Check(checks, failures, spawn.CellId == DoorCellId,
                "guard npc stands in front of the door (cell {0})", spawn.CellId);

            var npc = new Npc((int)spawn.Id, spawn);
            Check(checks, failures, npc.Template != null && npc.Template.Id == GuardTemplateId,
                "guard npc resolves template {0}", GuardTemplateId);

            var talkActions = NpcManager.Instance.GetNpcActions(GuardTemplateId)
                .Where(action => action.ActionType != null && action.ActionType.Contains(NpcActionTypeEnum.ACTION_TALK))
                .ToArray();
            Check(checks, failures, talkActions.Length > 0,
                "guard npc template exposes an ACTION_TALK action");

            // --- Overlay dialog scene / reply -------------------------------------
            var profile = NpcProfileCache.Instance.Get(GuardTemplateId);
            Check(checks, failures, profile != null, "overlay dialog profile exists for template {0}", GuardTemplateId);

            // Smoke character: probe on the entrance map, next to the door.
            const int probeStartCell = 371; // walkable neighbor of the door
            var character = CreateProbeCharacter(entrance, probeStartCell);
            Check(checks, failures, character != null, "probe character created");
            if (character == null)
                return;

            character.Record.Kamas = (ulong)KamasStart;
            entrance.Enter(character);
            Check(checks, failures, character.Map != null && character.Map.Id == EntranceMapId,
                "probe character is on the exterior map (cell {0})", character.Cell?.Id ?? -1);
            Check(checks, failures, entrance.IsActor(character), "probe character is registered on the map");

            // The guard npcId travels as a varUhShort in GameRolePlayNpcInformations.
            // The client's readVarShort() wraps values above 32767 (60004 -> -5532 ->
            // uint 4294961764) which breaks tooltip and click ("Unknown NPC id").
            var guardInfo = npc.GetGameContextActorInformations(character) as GameRolePlayNpcInformations;
            Check(checks, failures, guardInfo != null,
                "guard actor serializes as GameRolePlayNpcInformations with npcId {0} (template id)", GuardTemplateId);
            Check(checks, failures, guardInfo == null || guardInfo.NpcId < 32768,
                "guard npcId stays below 32768 (client varUhShort-safe, got {0})", guardInfo?.NpcId ?? 0);

            var packet = NpcOverlayService.Composer.Compose(character, npc);
            Check(checks, failures, packet != null, "overlay dialog composes for the guard");
            if (packet != null)
            {
                Check(checks, failures, packet.SceneKey == "roublard_church:entry",
                    "overlay scene key is 'roublard_church:entry' (got '{0}')", packet.SceneKey);
                Check(checks, failures, packet.MessageI18nId > 0,
                    "overlay message i18n id resolved ({0})", packet.MessageI18nId);
                var entryReply = packet.Replies?.FirstOrDefault(reply =>
                    string.Equals(reply.ActionJson?["type"]?.ToString(), "roublard_church_entry", StringComparison.OrdinalIgnoreCase));
                Check(checks, failures, entryReply != null, "overlay reply carries the 'roublard_church_entry' action");
                Check(checks, failures, entryReply != null && entryReply.TextId > 0,
                    "overlay reply has a pay-500-kamas label ({0})", entryReply?.TextId);
            }

            Check(checks, failures, DialogReplyActionRegistry.Get("roublard_church_entry") != null,
                "reply parser 'roublard_church_entry' is registered");

            // --- Execute the reply: 500 kamas -> teleport to interior ------------
            var dialog = new NpcDialog(character, npc);
            var kamasBefore = character.Kamas;
            bool executed;
            try
            {
                executed = DialogReplyAction.Execute(character, dialog,
                    "{\"type\":\"roublard_church_entry\"}",
                    new DialogReplyAction.LogContext
                    {
                        NpcTemplateId = GuardTemplateId,
                        SceneKey = "roublard_church:entry",
                        ReplyId = 3243910,
                        CharacterId = character.Id,
                        CharacterName = character.Name
                    });
            }
            catch (Exception ex)
            {
                executed = false;
                failures.Add("reply action threw: " + ex.Message);
            }

            Check(checks, failures, executed, "reply action 'roublard_church_entry' executed successfully");
            Check(checks, failures, character.Kamas == kamasBefore - (ulong)KamasCost,
                "500 kamas deducted (before={0}, after={1})", kamasBefore, character.Kamas);

            var landedInterior = WaitFor(() => character.Map != null && character.Map.Id == InteriorMapId &&
                                               character.Cell != null && character.Cell.Id == InteriorCellId,
                TimeSpan.FromSeconds(6));
            Check(checks, failures, landedInterior,
                "character teleported to church interior {0}/{1} (map={2}, cell={3})",
                InteriorMapId, InteriorCellId, character.Map?.Id, character.Cell?.Id);

            // --- Passage cell 288: walkable for the client + correct trigger -------
            var cell288 = interior.Cells[PassageCellId];
            Check(checks, failures, !cell288.Walkable,
                "cell {0} is marked non-walkable in the server map data (obstacle opens it for the client)", PassageCellId);

            var obstacles = interior.GetMapObstacles().ToArray();
            Check(checks, failures, obstacles.Any(o => o.ObstacleCellId == PassageCellId &&
                                                       o.State == (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED),
                "cell {0} is advertised OPENED in the map obstacles (client walkable)", PassageCellId);

            var mcid = interior.GetMapComplementaryInformationsDataMessage(character);
            var mcidObstacles = mcid?.Obstacles ?? new MapObstacle[0];
            Check(checks, failures, mcidObstacles.Any(o => o.ObstacleCellId == PassageCellId &&
                                                           o.State == (sbyte)MapObstacleStateEnum.OBSTACLE_OPENED),
                "MapComplementaryInformationsDataMessage carries the OPENED obstacle for cell {0}", PassageCellId);

            var trigger = interior.GetTriggers()
                .OfType<TeleportTrigger>()
                .FirstOrDefault(entry => entry.Record.MapId == InteriorMapId && entry.Record.CellId == PassageCellId);
            Check(checks, failures, trigger != null, "cell trigger exists for {0}/{1}", InteriorMapId, PassageCellId);
            if (trigger != null)
            {
                Check(checks, failures, trigger.DestinationMapId == SecretMapId && trigger.DestinationCellId == SecretCellId,
                    "trigger targets the Roublard repaire {0}/{1} (got {2}/{3})",
                    SecretMapId, SecretCellId, trigger.DestinationMapId, trigger.DestinationCellId);
                Check(checks, failures, trigger.DestinationMapId != EntranceMapId,
                    "trigger does NOT send the player back to the exterior map {0}", EntranceMapId);
                Check(checks, failures, trigger.DestinationMapId != LegacySecretMapId,
                    "trigger does NOT use the legacy [3,3] map {0}", LegacySecretMapId);
                Check(checks, failures, trigger.Record.TriggerType == CellTriggerType.END_MOVE_ON,
                    "trigger uses END_MOVE_ON (world convention, fires on arriving on the cell)");
                Check(checks, failures, trigger.IsAvailable,
                    "trigger is available (no required interactive element)");

                var applied = interior.ExecuteTrigger(CellTriggerType.END_MOVE_ON, cell288, character);
                Check(checks, failures, applied, "walking onto cell {0} fired the END_MOVE_ON trigger", PassageCellId);
            }

            var landedSecret = WaitFor(() => character.Map != null && character.Map.Id == SecretMapId &&
                                             character.Cell != null && character.Cell.Id == SecretCellId,
                TimeSpan.FromSeconds(6));
            Check(checks, failures, landedSecret,
                "character teleported to hidden passage {0}/{1} (map={2}, cell={3})",
                SecretMapId, SecretCellId, character.Map?.Id, character.Cell?.Id);
            Check(checks, failures, landedSecret && character.Map.Id != EntranceMapId,
                "character was NOT sent back to the exterior map {0}", EntranceMapId);

            // --- Repaire exit guard: back to Astrub / Roublard temple ------------
            var repaireSpawn = NpcManager.Instance.GetOneNpcSpawn(entry => entry.Id == RepaireGuardSpawnId);
            Check(checks, failures, repaireSpawn != null && repaireSpawn.MapId == SecretMapId && repaireSpawn.CellId == 219,
                "repaire guard spawn exists on {0}/219 (by the teleport statue)", SecretMapId);

            var repaireNpc = repaireSpawn != null ? new Npc((int)repaireSpawn.Id, repaireSpawn) : null;
            Check(checks, failures, repaireNpc != null && repaireNpc.Template != null &&
                                     repaireNpc.Template.Id == RepaireGuardTemplateId,
                "repaire guard resolves template {0} (< 32768, varUhShort-safe)", RepaireGuardTemplateId);

            Check(checks, failures, NpcProfileCache.Instance.Get(RepaireGuardTemplateId) != null,
                "repaire guard overlay profile exists");

            var repairePacket = repaireNpc != null ? NpcOverlayService.Composer.Compose(character, repaireNpc) : null;
            Check(checks, failures, repairePacket != null && repairePacket.SceneKey == "roublard_repaire:exit",
                "repaire overlay scene is 'roublard_repaire:exit' (got '{0}')", repairePacket?.SceneKey);

            var repaireReplies = repairePacket?.Replies?.Where(reply => reply.ActionJson != null).ToArray()
                ?? new NpcDialogOverlayPacket.OverlayReply[0];
            Check(checks, failures, repaireReplies.Length == 2,
                "repaire dialog offers exactly two choices (got {0})", repaireReplies.Length);
            Check(checks, failures, repaireReplies.Any(reply =>
                    string.Equals(reply.ActionJson?["type"]?.ToString(), "teleport", StringComparison.OrdinalIgnoreCase) &&
                    reply.ActionJson?["mapId"]?.ToString() == AstrubReturnMapId.ToString() &&
                    reply.ActionJson?["cellId"]?.ToString() == AstrubReturnCellId.ToString()),
                "first choice teleports back to Astrub {0}/{1}", AstrubReturnMapId, AstrubReturnCellId);
            Check(checks, failures, repaireReplies.Any(reply =>
                    string.Equals(reply.ActionJson?["type"]?.ToString(), "teleport", StringComparison.OrdinalIgnoreCase) &&
                    reply.ActionJson?["mapId"]?.ToString() == TempleMapId.ToString() &&
                    reply.ActionJson?["cellId"]?.ToString() == TempleCellId.ToString()),
                "second choice teleports to the Roublard temple {0}/{1}", TempleMapId, TempleCellId);

            var repaireDialog = new NpcDialog(character, repaireNpc);
            try
            {
                executed = DialogReplyAction.Execute(character, repaireDialog,
                    $"{{\"type\":\"teleport\",\"mapId\":{AstrubReturnMapId},\"cellId\":{AstrubReturnCellId}}}",
                    new DialogReplyAction.LogContext
                    {
                        NpcTemplateId = RepaireGuardTemplateId,
                        SceneKey = "roublard_repaire:exit",
                        ReplyId = 3243911,
                        CharacterId = character.Id,
                        CharacterName = character.Name
                    });
            }
            catch (Exception ex)
            {
                executed = false;
                failures.Add("repaire return-teleport reply threw: " + ex.Message);
            }
            Check(checks, failures, executed, "repaire 'return to Astrub' reply executed successfully");
            var backAstrub = WaitFor(() => character.Map != null && character.Map.Id == AstrubReturnMapId &&
                                            character.Cell != null && character.Cell.Id == AstrubReturnCellId,
                TimeSpan.FromSeconds(6));
            Check(checks, failures, backAstrub,
                "return to Astrub landed on {0}/{1} (map={2}, cell={3})",
                AstrubReturnMapId, AstrubReturnCellId, character.Map?.Id, character.Cell?.Id);

            var templeDialog = new NpcDialog(character, repaireNpc);
            try
            {
                executed = DialogReplyAction.Execute(character, templeDialog,
                    $"{{\"type\":\"teleport\",\"mapId\":{TempleMapId},\"cellId\":{TempleCellId}}}",
                    new DialogReplyAction.LogContext
                    {
                        NpcTemplateId = RepaireGuardTemplateId,
                        SceneKey = "roublard_repaire:exit",
                        ReplyId = 3243912,
                        CharacterId = character.Id,
                        CharacterName = character.Name
                    });
            }
            catch (Exception ex)
            {
                executed = false;
                failures.Add("repaire temple-teleport reply threw: " + ex.Message);
            }
            Check(checks, failures, executed, "repaire 'temple Roublard' reply executed successfully");
            var landedTemple = WaitFor(() => character.Map != null && character.Map.Id == TempleMapId &&
                                              character.Cell != null && character.Cell.Id == TempleCellId,
                TimeSpan.FromSeconds(6));
            Check(checks, failures, landedTemple,
                "transport to the temple roublard landed on {0}/{1} (map={2}, cell={3})",
                TempleMapId, TempleCellId, character.Map?.Id, character.Cell?.Id);

            // --- Tree / stele / door hitbox interactives ---------------------------
            var tree = entrance.GetInteractiveObject(TreeInteractiveSpawnId);
            Check(checks, failures, tree != null, "tree interactive {0} is still spawned (visible)", TreeInteractiveSpawnId);
            if (tree != null)
            {
                Check(checks, failures, tree.Position.Cell.Id == 120,
                    "tree interactive is back on cell 120 (cell={0})", tree.Position.Cell.Id);
                var treeSkills = tree.GetSkills().ToArray();
                Check(checks, failures, treeSkills.All(s => !(s is Stump.Server.WorldServer.Game.Interactives.Skills.SkillTeleport)),
                    "tree has no teleport skill (no longer an entrance) [skills={0}]",
                    string.Join(",", treeSkills.Select(s => s.GetType().Name + "(" + s.Id + "/" + (s.SkillTemplate?.Id ?? 0) + ")")));
                Check(checks, failures, !entrance.GetTriggers().Any(),
                    "exterior map has no cell trigger (no hidden door teleport)");
            }

            Check(checks, failures, entrance.GetInteractiveObjectByElementId(DoorHitboxElementId) == null,
                "no invisible door hitbox interactive ({0}) on the exterior map", DoorHitboxElementId);

            var stele = interior.GetInteractiveObject(SteleInteractiveSpawnId);
            Check(checks, failures, stele != null, "stele interactive {0} is still spawned (visible)", SteleInteractiveSpawnId);
            if (stele != null)
            {
                Check(checks, failures, stele.Position.Cell.Id == SteleCellId,
                    "stele sits on cell {0} (cell={1})", SteleCellId, stele.Position.Cell.Id);
                Check(checks, failures, !stele.GetSkills().Any(),
                    "stele has no skill (not clickable, does not trigger movement)");
                var steleInfo = mcid?.InteractiveElements?.OfType<Stump.DofusProtocol.Types.InteractiveElement>()
                    .FirstOrDefault(ie => ie.ElementId == SteleInteractiveSpawnId);
                Check(checks, failures, steleInfo == null || (steleInfo.EnabledSkills.Length == 0 && steleInfo.DisabledSkills.Length == 0),
                    "stele is sent to the client without any enabled/disabled skill");
            }

            var passage = interior.GetInteractiveObject(PassageInteractiveSpawnId);
            Check(checks, failures, passage != null && passage.Position.Cell.Id == PassageCellId,
                "passage graphic {0} is on cell {1}", PassageInteractiveSpawnId, PassageCellId);
            if (passage != null)
            {
                var passageSkills = passage.GetSkills().ToArray();
                var passageTeleports = passageSkills.OfType<Stump.Server.WorldServer.Game.Interactives.Skills.SkillTeleport>().ToArray();
                Check(checks, failures, passageTeleports.All(s =>
                        s.SkillTemplate?.Id == (int)Stump.DofusProtocol.Enums.SkillTemplateEnum.POINT_OUT_AN_EXIT),
                    "passage skills are point-out-exit teleports (walk to the cell, the trigger owns the transport) [skills={0}]",
                    string.Join(",", passageSkills.Select(s => s.GetType().Name + "(" + s.Id + "/" + (s.SkillTemplate?.Id ?? 0) + ")")));

                // The point-out-exit skill derives from the cell trigger (GenerateInteractivePlot in
                // InteractiveManager). It must never go back to the church exterior.
                foreach (var teleport in passageTeleports)
                {
                    var destination = teleport.GetPosition();
                    Check(checks, failures, destination != null && destination.Map?.Id == SecretMapId &&
                                               destination.Cell?.Id == SecretCellId,
                        "passage interactive teleport skill targets {0}/{1} (got {2}/{3})",
                        SecretMapId, SecretCellId, destination?.Map?.Id, destination?.Cell?.Id);
                }
            }
        }

        private static void EnsureAreaRunning(Map map)
        {
            try
            {
                if (map != null && map.Area != null && !map.Area.IsRunning)
                    map.Area.Start();
            }
            catch (Exception ex)
            {
                System.Console.Error.WriteLine("[roublard-church-smoke] cannot start area for map {0}: {1}", map?.Id, ex.Message);
            }
        }

        private static bool WaitFor(Func<bool> condition, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                    return true;
                Thread.Sleep(50);
            }
            return condition();
        }

        private static void Check(List<object> checks, List<string> failures, bool condition, string label, params object[] args)
        {
            var message = args == null || args.Length == 0 ? label : string.Format(label, args);
            checks.Add(new { check = message, pass = condition });
            if (!condition)
                failures.Add(message);
        }

        private static Character CreateProbeCharacter(Map map, int startCell)
        {
            var breed = BreedManager.Instance.GetBreed(PlayableBreedEnum.Feca);
            if (breed == null)
                return null;

            var account = new AccountData
            {
                Id = SmokeCharacterId,
                Login = "codex-roublard-church-smoke",
                Nickname = "CodexRoublardSmoke",
                UserGroupId = 0,
                BreedFlags = uint.MaxValue
            };
            var worldAccount = new WorldAccount
            {
                Id = SmokeCharacterId,
                Nickname = account.Nickname,
                Tokens = 0,
                NewTokens = 0
            };
            var client = new RecordingWorldClient(account, worldAccount);
            var record = new CharacterRecord(breed)
            {
                Id = SmokeCharacterId,
                Name = "CodexRoublardSmoke",
                AccountId = account.Id,
                MapId = map.Id,
                CellId = (short)startCell,
                Direction = DirectionsEnum.DIRECTION_EAST,
                Kamas = (ulong)KamasStart,
                Experience = ExperienceManager.Instance.GetCharacterLevelExperience(60)
            };
            client.Characters = new List<CharacterRecord> { record };
            var character = new ProbeCharacter(record, client);
            character.InitializeForSmoke(map, startCell, 60, 0);
            client.Character = character;
            return character;
        }

        private sealed class RecordingWorldClient : Stump.Server.WorldServer.Core.Network.WorldClient
        {
            public RecordingWorldClient(AccountData account, WorldAccount worldAccount)
                : base("headless:" + (account?.Login ?? "roublard-church-smoke"))
            {
                Account = account;
                WorldAccount = worldAccount;
                UserGroup = AccountManager.Instance.GetGroupOrDefault(account?.UserGroupId ?? 0);
            }

            public override void Send(Stump.DofusProtocol.Messages.Message message)
            {
                if (message == null)
                    return;

                OnMessageSent(message);
            }
        }

        private sealed class ProbeCharacter : Character
        {
            public ProbeCharacter(CharacterRecord record, RecordingWorldClient client)
                : base(record, client)
            {
            }

            public void InitializeForSmoke(Map map, int cellId, ushort level, int initiative)
            {
                var breed = BreedManager.Instance.GetBreed(BreedId);
                var cell = map.Cells[cellId];
                var look = breed?.GetLook(Sex, true) ?? new ActorLook(1);

                SetCharacterPrivateProperty(this, "Breed", breed);
                SetCharacterPrivateProperty(this, "Head", BreedManager.Instance.GetHead(Record.Head));
                SetCharacterPrivateProperty(this, "Inventory", new Inventory(this));
                SetCharacterPrivateProperty(this, "Spells", new SpellInventory(this));
                SetCharacterPrivateProperty(this, "Jobs", new JobsCollection(this));
                SetCharacterPrivateProperty(this, "FriendsBook", new FriendsBook(this));
                SetCharacterPrivateProperty(this, "Shortcuts", new ShortcutBar(this));
                Stats = new StatsFields(this);
                Stats.Initialize(Record);
                Stats[PlayerFields.Initiative].Additional = initiative;
                Look = look;
                Position = new ObjectPosition(map, cell, DirectionsEnum.DIRECTION_EAST);
                SetCharacterPrivateProperty(this, "Level", level);
                SetCharacterRuntimeFlag(this, "m_inWorld", true);
                SetCharacterPrivateProperty(this, "IsLoggedIn", true);
            }

            private static void SetCharacterRuntimeFlag(Character character, string fieldName, bool value)
            {
                typeof(Character).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(character, value);
            }

            private static void SetCharacterPrivateProperty(Character character, string propertyName, object value)
            {
                var setter = typeof(Character).GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.GetSetMethod(true);
                setter?.Invoke(character, new[] { value });
            }
        }
    }
}

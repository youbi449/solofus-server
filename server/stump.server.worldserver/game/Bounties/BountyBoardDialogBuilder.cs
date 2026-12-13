using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Core.I18N;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Services;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Builds dynamic NPC dialog for Bounty Board NPCs.
    /// Displays available contracts for the current zone.
    /// 
    /// IMPORTANT: All IDs must be < 32768 to avoid signed VarShort overflow in client protocol
    /// </summary>
    public static class BountyBoardDialogBuilder
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        // Reserved I18N ID ranges for bounty system (must be < 32768)
        // Using 31800-31900 for board messages (safe range, verified free in D2O)
        private const int BOARD_MESSAGE_AVAILABLE = 31800;
        private const int BOARD_MESSAGE_BUSY = 31801;
        private const int BOARD_REPLY_LEAVE = 31802;
        private const int BOARD_MESSAGE_ERROR = 31803;
        private const int REPLY_ID_BASE = 31810;
        private const int BOARD_REPLY_ABANDON_REQUEST = 31890;
        private const int BOARD_MESSAGE_ABANDON_CONFIRM = 31891;
        private const int BOARD_REPLY_ABANDON_YES = 31892;
        private const int BOARD_REPLY_ABANDON_NO = 31893;
        private const int BOARD_REPLY_REFRESH = 31894;
        private const int BOARD_MESSAGE_MODE_CHOICE = 31895;
        private const int BOARD_REPLY_MODE_HUNTING = 31896;
        private const int BOARD_REPLY_MODE_GATHERING = 31897;
        private const int BOARD_REPLY_MODE_CRAFTING = 31898;
        private const int BOARD_REPLY_MODE_MIXED = 31899;
        private const int BOARD_REPLY_MODE_PVP = 31889;
        private const int BOARD_REPLY_MODE_BACK = 31900;
        // The card grid is a 2x2 layout. Keep the server payload aligned with
        // the client so no fifth contract is silently hidden by the UI.
        private const int MAX_BOARD_CONTRACTS = 4;

        /// <summary>
        /// NPC Template IDs that are bounty boards (Kind = "bounty_board")
        /// </summary>
        public const int BOUNTY_BOARD_TEMPLATE_ID = 31700;

        public static readonly HashSet<int> BountyBoardTemplateIds = new HashSet<int>
        {
            BOUNTY_BOARD_TEMPLATE_ID
        };

        /// <summary>
        /// Check if an NPC is a bounty board
        /// </summary>
        public static bool IsBountyBoard(Npc npc)
        {
            if (npc?.Template == null)
                return false;

            // Check by template ID
            if (BountyBoardTemplateIds.Contains(npc.Template.Id))
                return true;

            // Check by profile Kind
            var profile = NpcProfileCache.Instance?.Get(npc.Template.Id);
            if (profile?.Profile != null && 
                !string.IsNullOrEmpty(profile.Profile.Kind) && 
                profile.Profile.Kind.Equals("bounty_board", StringComparison.OrdinalIgnoreCase))
            {
                // Cache for future lookups
                BountyBoardTemplateIds.Add(npc.Template.Id);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Build the dialog packet for a bounty board interaction
        /// </summary>
        public static NpcDialogOverlayPacket BuildDialog(Character character, Npc npc)
        {
            if (character == null || npc == null)
                return null;

            try
            {
                // Get current zone
                var subAreaId = character.Map?.SubArea?.Id ?? 0;
                if (subAreaId <= 0)
                {
                    Logger.Warn("[BountyBoardDialogBuilder] Character {0} has no valid SubArea", character.Name);
                    return BuildErrorDialog(npc, "Zone non valide pour les primes.");
                }

                var areaId = BountyReputationService.ResolveAreaId(subAreaId);
                var cycleStates = BountyCycleService.GetStates(character.Id, areaId);
                // Hunting uses the procedural 1-10 series and never opens the
                // legacy route-choice dialog. Atelier and Guerre keep the old
                // cycle flow until their own series designs are implemented.
                var pendingChoice = cycleStates.FirstOrDefault(state =>
                    state != null && state.Category != BountyCycleCategory.Hunting &&
                    ShouldOpenCycleChoice(state));
                if (pendingChoice != null)
                    return BuildCycleChoiceDialog(character, npc, pendingChoice);

                var pendingGladiator = cycleStates.FirstOrDefault(state =>
                    state.Route == BountyCycleRoute.WarGladiator &&
                    (state.PendingCheckpoint == BountyCycleCheckpoint.Special ||
                     state.PendingCheckpoint == BountyCycleCheckpoint.Finale));
                if (pendingGladiator != null &&
                    !BountySlotManager.Instance.HasPendingCycleMilestone(character, pendingGladiator, subAreaId))
                    return BuildGladiatorModeDialog(npc, pendingGladiator);

                return BuildModeChoiceDialog(character, npc);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyBoardDialogBuilder] Error building dialog for character {0}", character.Name);
                return BuildErrorDialog(npc, "Erreur lors du chargement des contrats.");
            }
        }

        internal static bool ShouldOpenCycleChoice(BountyCycleState state)
        {
            return state != null && !state.Route.HasValue &&
                   (state.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
                    state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred);
        }

        internal static NpcDialogOverlayPacket BuildCycleChoiceDialog(Character character, Npc npc,
            BountyCycleState state)
        {
            if (character == null || npc == null || state == null)
                return null;

            var routes = BountyCycleService.GetRoutes(state.Category).Take(2).ToArray();
            if (routes.Length != 2)
                return BuildErrorDialog(npc, "Aucune voie n'est disponible pour ce cycle.");

            var dungeonAvailable = state.Category != BountyCycleCategory.Hunting ||
                                   BountySlotManager.Instance.HasDungeonInZone(character.Map?.SubArea?.Id ?? 0);

            var text = BuildCycleChoiceMessage(state);
            var i18nTexts = new Dictionary<uint, string>
            {
                [31870u] = text,
                [31871u] = BountyCycleService.GetRouteDisplayName(routes[0], dungeonAvailable),
                [31872u] = BountyCycleService.GetRouteDisplayName(routes[1], dungeonAvailable),
                [31873u] = "Plus tard"
            };
            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                BuildCycleRouteReply(1, 31871, state.Category, routes[0], dungeonAvailable, state.Step),
                BuildCycleRouteReply(2, 31872, state.Category, routes[1], dungeonAvailable, state.Step),
                new NpcDialogOverlayPacket.OverlayReply(3, 31873, "Plus tard",
                    new JObject { ["type"] = "bounty:cycle:later" }, true)
            };
            return NpcDialogOverlayPacket.CreateDynamic(npc.Template.Id, "bounty_board:cycle_choice",
                31870, text, replies, i18nTexts, BuildCycleExtraPayload(character));
        }

        internal static string BuildCycleChoiceMessage(BountyCycleState state)
        {
            if (state == null)
                return "Choisissez une voie pour continuer votre série.";

            var text = "Votre série " + BountyCycleService.GetCategoryLabel(state.Category) +
                       " atteint " + state.Step + "/10. Choisissez la voie de ses contrats spéciaux.";
            if (state.DeferredCompletions > 0)
            {
                text += " " + state.DeferredCompletions +
                        (state.DeferredCompletions > 1
                            ? " progressions sont en attente. Elles seront récupérées après votre choix."
                            : " progression est en attente. Elle sera récupérée après votre choix.");
            }
            return text;
        }

        private static NpcDialogOverlayPacket.OverlayReply BuildCycleRouteReply(int replyId, int textId,
            BountyCycleCategory category, BountyCycleRoute route, bool dungeonAvailable, int step)
        {
            return new NpcDialogOverlayPacket.OverlayReply(replyId, textId,
                BountyCycleService.GetRouteDisplayName(route, dungeonAvailable), new JObject
                {
                    ["type"] = "bounty:cycle:select",
                    ["category"] = category.ToString(),
                    ["route"] = route.ToString(),
                    ["step"] = step,
                    ["title"] = BountyCycleService.GetRouteDisplayName(route, dungeonAvailable),
                    ["description"] = BountyCycleService.GetRouteDescription(route, dungeonAvailable),
                    ["badge"] = BountyCycleService.GetRouteBadge(route),
                    ["specialSummary"] = BountyCycleService.GetRouteMilestoneSummary(
                        route, BountyCycleCheckpoint.Special, dungeonAvailable),
                    ["finaleSummary"] = BountyCycleService.GetRouteMilestoneSummary(
                        route, BountyCycleCheckpoint.Finale, dungeonAvailable)
                }, true);
        }

        internal static NpcDialogOverlayPacket BuildGladiatorModeDialog(Npc npc, BountyCycleState state)
        {
            if (npc == null || state == null)
                return null;

            var text = "Choisissez le format Kolizéum de ce contrat " +
                       (state.PendingCheckpoint == BountyCycleCheckpoint.Finale ? "final." : "spécial.");
            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                BuildGladiatorModeReply(1, 31875, "Kolizéum 1v1", "1v1", state.Step),
                BuildGladiatorModeReply(2, 31876, "Kolizéum 3v3", "3v3", state.Step),
                new NpcDialogOverlayPacket.OverlayReply(3, 31873, "Plus tard",
                    new JObject { ["type"] = "bounty:cycle:later" }, true)
            };
            var texts = new Dictionary<uint, string>
            {
                [31870u] = text,
                [31875u] = "Kolizéum 1v1",
                [31876u] = "Kolizéum 3v3",
                [31873u] = "Plus tard"
            };
            return NpcDialogOverlayPacket.CreateDynamic(npc.Template.Id, "bounty_board:cycle_gladiator_mode",
                31870, text, replies, texts);
        }

        private static NpcDialogOverlayPacket.OverlayReply BuildGladiatorModeReply(int replyId, int textId,
            string title, string mode, int step)
        {
            return new NpcDialogOverlayPacket.OverlayReply(replyId, textId, title, new JObject
            {
                ["type"] = "bounty:cycle:gladiator-mode",
                ["mode"] = mode,
                ["step"] = step,
                ["title"] = title,
                ["description"] = mode == "1v1"
                    ? "Un duel rapide. Une victoire valide le contrat."
                    : "Un combat d'équipe. Une victoire valide le contrat."
            }, true);
        }

        public static NpcDialogOverlayPacket BuildDialogForMode(Character character, Npc npc, BountyBoardMode mode)
        {
            if (character == null || npc == null)
                return null;

            if (mode == BountyBoardMode.Gathering ||
                (mode == BountyBoardMode.PvP && !BountySlotManager.CanAccessWarBounties(character)))
                return BuildModeChoiceDialog(character, npc);

            try
            {
                var subAreaId = character.Map?.SubArea?.Id ?? 0;
                if (subAreaId <= 0)
                    return BuildErrorDialog(npc, "Zone non valide pour les contrats.");

                var slots = BountySlotManager.Instance.GetSlotsForZone(character, subAreaId, mode) ?? new List<BountySlotRecord>();
                var availableSlots = slots.Where(s => s.Status == BountySlotStatus.Available && !s.IsExpired && CraftSupplyCatalog.CanOffer(character, s)).ToList();
                var activeTurnIns = slots
                    .Where(s => s.Status == BountySlotStatus.Active && s.RequiresTurnIn)
                    .ToList();
                var hasActiveContracts = ContainsActiveContract(slots);
                var isWorldScope = BountySlotManager.Instance.IsWorldScopeZone(subAreaId);
                var hasAbandonableSeries = mode == BountyBoardMode.Hunting &&
                    slots.Any(slot => slot != null && slot.IsHuntingSeries &&
                                      slot.Status != BountySlotStatus.Completed);
                var hasAbandonableContracts = hasActiveContracts || hasAbandonableSeries;
                var inProgressSlots = SelectInProgressHuntingSlots(slots);

                if (mode == BountyBoardMode.Hunting &&
                    BountySlotManager.Instance.IsHuntingCampaignComplete(character, subAreaId))
                    return BuildCampaignCompleteDialog(character, npc);

                if (ShouldBuildModeUnavailable(availableSlots.Count, activeTurnIns.Count, hasAbandonableContracts))
                    return AddAmbushOption(character, npc, mode, BuildModeUnavailableDialog(character, npc, mode));

                return AddAmbushOption(character, npc, mode, BuildAvailableDialog(character, npc, availableSlots, activeTurnIns, hasAbandonableContracts,
                    allowRefresh: mode != BountyBoardMode.Hunting, allowModeChoice: true, boardMode: mode,
                    isWorldScope: isWorldScope, inProgressSlots: inProgressSlots));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyBoardDialogBuilder] Error building {0} dialog for character {1}", mode, character.Name);
                return BuildErrorDialog(npc, "Erreur lors du chargement des contrats.");
            }
        }

        private static NpcDialogOverlayPacket BuildCampaignCompleteDialog(Character character, Npc npc)
        {
            const int completeTextId = 31885;
            const int replayTextId = 31886;
            var texts = new Dictionary<uint, string>
            {
                [completeTextId] = "Campagne accomplie",
                [replayTextId] = "Nouvelle expédition",
                [BOARD_REPLY_LEAVE] = "Partir"
            };
            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                new NpcDialogOverlayPacket.OverlayReply(1, replayTextId, texts[replayTextId],
                    new JObject { ["type"] = "bounty:campaign:replay" }, true),
                new NpcDialogOverlayPacket.OverlayReply(2, BOARD_REPLY_LEAVE, "Partir",
                    new JObject { ["type"] = "end" }, true)
            };
            return NpcDialogOverlayPacket.CreateDynamic(npc.Template.Id, "bounty_board:campaign_complete",
                completeTextId, texts[completeTextId], replies, texts, BuildCycleExtraPayload(character));
        }

        private static NpcDialogOverlayPacket AddAmbushOption(Character character, Npc npc,
            BountyBoardMode mode, NpcDialogOverlayPacket packet)
        {
            if (mode != BountyBoardMode.PvP || packet == null || character.BountyAmbush == null)
                return packet;
            var areaId = character.Map.Area.Id;
            var enabled = character.BountyAmbush.IsEnabled(areaId);
            const int textId = 31930;
            var label = "Défier les chasseurs dans cette zone";
            var replies = packet.Replies.ToList();
            replies.Add(new NpcDialogOverlayPacket.OverlayReply(replies.Max(reply => reply.ReplyId) + 1,
                textId, label, new JObject {
                    ["type"] = "bounty:ambush:set", ["areaId"] = areaId,
                    ["enabled"] = !enabled, ["checked"] = enabled
                }, true));
            var texts = packet.CustomI18nTexts.ToDictionary(pair => pair.Key, pair => pair.Value);
            texts[(uint)textId] = label;
            return NpcDialogOverlayPacket.CreateDynamic(npc.Template.Id, packet.SceneKey,
                packet.MessageI18nId, packet.ResolvedText, replies, texts, packet.ExtraPayload);
        }

        internal static bool ShouldBuildModeUnavailable(int availableCount, int activeTurnInCount,
            bool hasActiveContracts)
        {
            return availableCount == 0 && activeTurnInCount == 0 && !hasActiveContracts;
        }

        internal static bool ContainsActiveContract(IEnumerable<BountySlotRecord> slots)
        {
            return slots != null && slots.Any(slot =>
                slot != null && slot.Status == BountySlotStatus.Active);
        }

        private static NpcDialogOverlayPacket BuildModeChoiceDialog(Character character, Npc npc)
        {
            var reputationLine = BuildReputationLine(character);
            var message = "Quel type de mandat recherchez-vous ?";
            if (!string.IsNullOrWhiteSpace(reputationLine))
                message += "\n" + reputationLine;

            var i18nTexts = new Dictionary<uint, string>
            {
                [(uint)BOARD_MESSAGE_MODE_CHOICE] = message,
                [(uint)BOARD_REPLY_MODE_HUNTING] = "Chasse",
                [(uint)BOARD_REPLY_MODE_CRAFTING] = "Atelier",
                [(uint)BOARD_REPLY_LEAVE] = "Partir"
            };

            if (BountySlotManager.CanAccessWarBounties(character))
                i18nTexts[(uint)BOARD_REPLY_MODE_PVP] = "Guerre";

            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                BuildModeReply(1, BOARD_REPLY_MODE_HUNTING, "Chasse", BountyBoardMode.Hunting),
                BuildModeReply(2, BOARD_REPLY_MODE_CRAFTING, "Atelier", BountyBoardMode.Crafting),
            };

            if (BountySlotManager.CanAccessWarBounties(character))
                replies.Add(BuildModeReply(3, BOARD_REPLY_MODE_PVP, "Guerre", BountyBoardMode.PvP));

            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var deferredChoice = BountyCycleService.GetStates(character.Id,
                    BountyReputationService.ResolveAreaId(subAreaId))
                .FirstOrDefault(state => state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred &&
                                         !state.Route.HasValue &&
                                         state.Category != BountyCycleCategory.Hunting);
            if (deferredChoice != null)
            {
                const uint chooseRouteTextId = 31874u;
                i18nTexts[chooseRouteTextId] = "Choisir ma voie - " +
                                               BountyCycleService.GetCategoryLabel(deferredChoice.Category);
                replies.Add(new NpcDialogOverlayPacket.OverlayReply(replies.Count + 1, (int)chooseRouteTextId,
                    i18nTexts[chooseRouteTextId], new JObject
                    {
                        ["type"] = "bounty:cycle:open",
                        ["category"] = deferredChoice.Category.ToString()
                    }, true));
            }

            replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                replies.Count + 1,
                BOARD_REPLY_LEAVE,
                "Partir",
                new JObject { ["type"] = "end" },
                true
            ));

            Logger.Debug("[BountyBoardDialogBuilder] BuildModeChoiceDialog for {0}: sending {1} replies: {2}",
                character.Name, replies.Count, string.Join(", ", replies.Select(r => $"{r.ReplyId}:{r.ResolvedText}")));

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:mode_choice",
                BOARD_MESSAGE_MODE_CHOICE,
                message,
                replies,
                i18nTexts,
                BuildCycleExtraPayload(character)
            );
        }

        private static NpcDialogOverlayPacket BuildModeUnavailableDialog(Character character, Npc npc, BountyBoardMode mode)
        {
            var modeLabel = GetBoardModeLabel(mode);
            var message = $"Aucun mandat de type \"{modeLabel}\" n'est disponible dans cette zone pour le moment. Choisissez un autre type de contrat.";
            if (mode == BountyBoardMode.Crafting)
                message = "Aucune commande accessible pour vos métiers et votre niveau actuel. " + CraftSupplyCatalog.NextMilestoneHint(character);
            var packet = BuildModeChoiceDialog(character, npc);
            if (packet == null)
                return BuildErrorDialog(npc, message);

            var i18nTexts = new Dictionary<uint, string>
            {
                [(uint)BOARD_MESSAGE_MODE_CHOICE] = message,
                [(uint)BOARD_REPLY_MODE_HUNTING] = "Chasse",
                [(uint)BOARD_REPLY_MODE_CRAFTING] = "Atelier",
                [(uint)BOARD_REPLY_MODE_PVP] = "Guerre",
                [(uint)BOARD_REPLY_LEAVE] = "Partir"
            };

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:mode_unavailable",
                BOARD_MESSAGE_MODE_CHOICE,
                message,
                packet.Replies,
                i18nTexts,
                BuildCycleExtraPayload(character)
            );
        }

        private static NpcDialogOverlayPacket.OverlayReply BuildModeReply(int replyId, int textId, string text, BountyBoardMode mode)
        {
            return new NpcDialogOverlayPacket.OverlayReply(
                replyId,
                textId,
                text,
                new JObject
                {
                    ["type"] = "bounty:board:mode",
                    ["mode"] = mode.ToString()
                },
                true
            );
        }

        internal static Dictionary<string, object> BuildCycleExtraPayload(Character character)
        {
            var subAreaId = character?.Map?.SubArea?.Id ?? 0;
            var areaId = BountyReputationService.ResolveAreaId(subAreaId);
            var states = character != null && areaId > 0
                ? BountyCycleService.GetStates(character.Id, areaId)
                : null;

            var entries = BountyCycleService.BuildOverlayPayload(states)
                .Cast<Dictionary<string, object>>()
                .ToList();
            if (character != null && subAreaId > 0)
            {
                var hunting = BountySlotManager.Instance
                    .BuildHuntingSeriesOverlayPayload(character, subAreaId);
                var huntingIndex = entries.FindIndex(entry =>
                    entry.TryGetValue("id", out var id) &&
                    string.Equals(id as string, "hunting", System.StringComparison.OrdinalIgnoreCase));
                if (huntingIndex >= 0)
                    entries[huntingIndex] = hunting;
                else
                    entries.Insert(0, hunting);
            }

            return new Dictionary<string, object>
            {
                { "cycleProgress", entries.ToArray() }
            };
        }

        internal static BountyCycleState FindDeferredCycleChoice(Character character, BountyBoardMode? boardMode)
        {
            if (character == null)
                return null;

            var subAreaId = character.Map?.SubArea?.Id ?? 0;
            var areaId = BountyReputationService.ResolveAreaId(subAreaId);
            if (areaId <= 0)
                return null;

            var states = BountyCycleService.GetStates(character.Id, areaId);
            var category = ResolveCycleCategory(boardMode);
            return states.FirstOrDefault(state =>
                state != null &&
                state.Category != BountyCycleCategory.Hunting &&
                !state.Route.HasValue &&
                (state.PendingCheckpoint == BountyCycleCheckpoint.Choice ||
                 state.PendingCheckpoint == BountyCycleCheckpoint.ChoiceDeferred) &&
                (category == null || state.Category == category.Value));
        }

        internal static BountyCycleCategory? ResolveCycleCategory(BountyBoardMode? boardMode)
        {
            if (!boardMode.HasValue)
                return null;
            switch (boardMode.Value)
            {
                case BountyBoardMode.Crafting:
                    return BountyCycleCategory.Crafting;
                case BountyBoardMode.PvP:
                    return BountyCycleCategory.War;
                case BountyBoardMode.Hunting:
                    return BountyCycleCategory.Hunting;
                default:
                    return null;
            }
        }

        internal static List<NpcDialogOverlayPacket.OverlayReply> BuildModeTabReplies(int firstReplyId, bool includePvp)
        {
            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                BuildModeReply(firstReplyId, BOARD_REPLY_MODE_HUNTING, "Chasse", BountyBoardMode.Hunting),
                BuildModeReply(firstReplyId + 1, BOARD_REPLY_MODE_CRAFTING, "Atelier", BountyBoardMode.Crafting)
            };

            if (includePvp)
                replies.Add(BuildModeReply(firstReplyId + 2, BOARD_REPLY_MODE_PVP, "Guerre", BountyBoardMode.PvP));

            return replies;
        }

        /// <summary>
        /// Build dialog when bounties are available (multi-target aware)
        /// </summary>
        internal static IReadOnlyList<BountySlotRecord> SelectInProgressHuntingSlots(
            IEnumerable<BountySlotRecord> slots)
        {
            if (slots == null)
                return new List<BountySlotRecord>(0);

            return slots.Where(slot => slot != null &&
                                       slot.Id > 0 &&
                                       slot.Status == BountySlotStatus.Active &&
                                       slot.IsHuntingSeries &&
                                       !slot.RequiresTurnIn)
                .OrderBy(slot => slot.Slot)
                .ToList();
        }

        private static NpcDialogOverlayPacket BuildAvailableDialog(Character character, Npc npc, List<BountySlotRecord> availableSlots,
            List<BountySlotRecord> activeTurnIns, bool hasActiveContracts, bool allowRefresh = true,
            bool allowModeChoice = false, BountyBoardMode? boardMode = null, bool isWorldScope = false,
            IReadOnlyList<BountySlotRecord> inProgressSlots = null)
        {
            var replies = new List<NpcDialogOverlayPacket.OverlayReply>();
            var i18nTexts = new Dictionary<uint, string>();
            var progressSlots = inProgressSlots ?? new List<BountySlotRecord>(0);

            // Main message text
            var mainMessage = BuildMainMessage(character, availableSlots, activeTurnIns, isWorldScope);
            if (boardMode == BountyBoardMode.Crafting) mainMessage += "\n" + CraftSupplyCatalog.NextMilestoneHint(character);
            if (availableSlots.Count == 0 && activeTurnIns.Count == 0 && progressSlots.Count == 0)
            {
                mainMessage = isWorldScope
                    ? "Je n'ai plus de nouveau contrat de destination à proposer pour le moment. Vous pouvez toutefois abandonner vos contrats en cours."
                    : "Je n'ai plus de nouveau contrat à proposer ici. Vous pouvez toutefois abandonner vos contrats en cours.";
            }
            i18nTexts[(uint)BOARD_MESSAGE_AVAILABLE] = mainMessage;

            int replyIndex = 1;
            var refreshPreview = allowRefresh
                ? BountySlotManager.Instance.GetRefreshOfferPreview(character, character.Map?.SubArea?.Id ?? 0, boardMode)
                : BountyRefreshOfferPreview.Unavailable;
            var contractReplyLimit = MAX_BOARD_CONTRACTS;

            foreach (var slot in activeTurnIns.OrderBy(s => s.Slot))
            {
                if (slot == null || slot.Id <= 0)
                    continue;

                if (replies.Count >= contractReplyLimit)
                    break;

                var replyText = PrefixDestinationTitle(GetTurnInReplyText(slot), slot, isWorldScope);

                // Use slot index for i18n ID (safe range)
                var replyLangId = REPLY_ID_BASE + replyIndex;
                i18nTexts[(uint)replyLangId] = replyText;

                // Build action JSON
                var reward = BountyCompletionRewardService.CalculateReward(character, slot);
                var actionJson = new JObject
                {
                    ["type"] = "bounty:turnin",
                    ["slotId"] = slot.Id,
                    ["mode"] = (slot.BoardMode ?? BountyBoardMode.Mixed).ToString(),
                    ["card"] = BuildCardJson(slot, reward, isTurnIn: true,
                        objectiveType: slot.ObjectiveTypeEnum.ToString(),
                        objective: GetSlotDescription(slot),
                        progress: GetTurnInProgressLabel(slot))
                };

                replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                    replyIndex,      // replyId
                    replyLangId,     // textId
                    replyText,       // resolvedText
                    actionJson,      // actionJson
                    true             // isAvailable
                ));

                replyIndex++;
            }

            // Build replies for available bounty slots
            foreach (var slot in availableSlots.OrderBy(s => s.Slot))
            {
                if (slot == null || slot.Id <= 0)
                    continue;

                if (replies.Count >= contractReplyLimit)
                    break;

                var rarityTag = GetRarityTag(slot.Rarity);
                var kindTag = GetContractKindTag(slot.ContractKind);
                var treasureName = GetTreasureName(slot.Rarity);
                var reward = BountyCompletionRewardService.CalculateReward(character, slot);
                var targetsDescription = GetSlotDescription(slot);
                var seriesLabel = GetHuntingSeriesLabel(slot);
                var seriesTag = string.IsNullOrEmpty(seriesLabel)
                    ? string.Empty
                    : "[" + seriesLabel + "] ";
                var baseReplyText = $"{seriesTag}{kindTag}{rarityTag}{targetsDescription} - {treasureName}, {BountyCompletionRewardService.FormatReward(reward)}";
                var replyText = PrefixDestinationTitle(baseReplyText, slot, isWorldScope);

                var replyLangId = REPLY_ID_BASE + replyIndex;
                i18nTexts[(uint)replyLangId] = replyText;

                var actionJson = new JObject
                {
                    ["type"] = "bounty:accept",
                    ["slotId"] = slot.Id,
                    ["mode"] = (slot.BoardMode ?? BountyBoardMode.Mixed).ToString(),
                    ["card"] = BuildCardJson(slot, reward, isTurnIn: false,
                        objectiveType: slot.ObjectiveTypeEnum.ToString(),
                        objective: targetsDescription,
                        progress: null)
                };

                replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                    replyIndex,
                    replyLangId,
                    replyText,
                    actionJson,
                    true
                ));

                replyIndex++;
            }

            foreach (var slot in progressSlots)
            {
                if (slot == null || slot.Id <= 0)
                    continue;

                if (replies.Count >= contractReplyLimit)
                    break;

                var reward = BountyCompletionRewardService.CalculateReward(character, slot);
                var targetsDescription = GetSlotDescription(slot);
                var seriesLabel = GetHuntingSeriesLabel(slot);
                var seriesTag = string.IsNullOrEmpty(seriesLabel)
                    ? string.Empty
                    : "[" + seriesLabel + "] ";
                var replyText = PrefixDestinationTitle(
                    seriesTag + "En cours - " + targetsDescription, slot, isWorldScope);
                var replyLangId = REPLY_ID_BASE + replyIndex;
                i18nTexts[(uint)replyLangId] = replyText;
                var actionJson = new JObject
                {
                    ["type"] = "bounty:progress",
                    ["slotId"] = slot.Id,
                    ["mode"] = (slot.BoardMode ?? BountyBoardMode.Hunting).ToString(),
                    ["card"] = BuildCardJson(slot, reward, isTurnIn: false,
                        objectiveType: slot.ObjectiveTypeEnum.ToString(),
                        objective: targetsDescription,
                        progress: GetTurnInProgressLabel(slot),
                        cardKind: "active")
                };

                replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                    replyIndex,
                    replyLangId,
                    replyText,
                    actionJson,
                    true
                ));

                replyIndex++;
            }

            if (refreshPreview.CanRefresh)
            {
                var refreshText = refreshPreview.IsFree
                    ? (refreshPreview.FreeRefreshCredits > 0
                        ? $"Renouveler les contrats gratuitement ({refreshPreview.FreeRefreshCredits} restant)"
                        : "Renouveler les contrats gratuitement")
                    : $"Renouveler les contrats ({FormatKamas(refreshPreview.Cost)} kamas)";

                i18nTexts[(uint)BOARD_REPLY_REFRESH] = refreshText;
                var refreshAction = new JObject { ["type"] = "bounty:refresh" };
                if (boardMode.HasValue)
                    refreshAction["mode"] = boardMode.Value.ToString();

                replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                    replyIndex,
                    BOARD_REPLY_REFRESH,
                    refreshText,
                    refreshAction,
                    true
                ));
                replyIndex++;
            }

            if (allowModeChoice)
            {
                i18nTexts[(uint)BOARD_REPLY_MODE_HUNTING] = "Chasse";
                i18nTexts[(uint)BOARD_REPLY_MODE_CRAFTING] = "Atelier";
                var includePvp = BountySlotManager.CanAccessWarBounties(character);
                if (includePvp)
                    i18nTexts[(uint)BOARD_REPLY_MODE_PVP] = "Guerre";

                var modeTabs = BuildModeTabReplies(replyIndex, includePvp);
                replies.AddRange(modeTabs);
                replyIndex += modeTabs.Count;
            }

            var deferredChoice = FindDeferredCycleChoice(character, boardMode);
            if (deferredChoice != null)
            {
                const uint chooseRouteTextId = 31874u;
                i18nTexts[chooseRouteTextId] = "Choisir la voie";
                replies.Add(new NpcDialogOverlayPacket.OverlayReply(replyIndex, (int)chooseRouteTextId,
                    i18nTexts[chooseRouteTextId], new JObject
                    {
                        ["type"] = "bounty:cycle:open",
                        ["category"] = deferredChoice.Category.ToString()
                    }, true));
                replyIndex++;
            }

            if (hasActiveContracts)
            {
                i18nTexts[(uint)BOARD_REPLY_ABANDON_REQUEST] = "Abandonner mes contrats en cours";
                replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                    replyIndex,
                    BOARD_REPLY_ABANDON_REQUEST,
                    "Abandonner mes contrats en cours",
                    new JObject { ["type"] = "bounty:abandon:confirm" },
                    true
                ));
                replyIndex++;
            }

            // Add "Leave" reply
            i18nTexts[(uint)BOARD_REPLY_LEAVE] = "Partir";
            replies.Add(new NpcDialogOverlayPacket.OverlayReply(
                replyIndex,
                BOARD_REPLY_LEAVE,
                "Partir",
                new JObject { ["type"] = "end" },
                true
            ));

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:available",
                BOARD_MESSAGE_AVAILABLE,
                mainMessage,
                replies,
                i18nTexts,
                BuildCycleExtraPayload(character)
            );
        }

        public static NpcDialogOverlayPacket BuildAbandonConfirmDialog(Npc npc)
        {
            if (npc?.Template == null)
                return null;

            var message = "Êtes-vous sûr de vouloir abandonner vos contrats en cours ?";
            var i18nTexts = new Dictionary<uint, string>
            {
                [(uint)BOARD_MESSAGE_ABANDON_CONFIRM] = message,
                [(uint)BOARD_REPLY_ABANDON_YES] = "Oui",
                [(uint)BOARD_REPLY_ABANDON_NO] = "Non"
            };

            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                new NpcDialogOverlayPacket.OverlayReply(
                    1,
                    BOARD_REPLY_ABANDON_YES,
                    "Oui",
                    new JObject { ["type"] = "bounty:abandon:yes" },
                    true
                ),
                new NpcDialogOverlayPacket.OverlayReply(
                    2,
                    BOARD_REPLY_ABANDON_NO,
                    "Non",
                    new JObject { ["type"] = "bounty:abandon:no" },
                    true
                )
            };

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:abandon_confirm",
                BOARD_MESSAGE_ABANDON_CONFIRM,
                message,
                replies,
                i18nTexts
            );
        }

        /// <summary>
        /// Build dialog when player already has active contracts
        /// </summary>
        private static NpcDialogOverlayPacket BuildBusyDialog(Npc npc, int activeCount)
        {
            var message = $"Vous avez déjà {activeCount} contrat(s) en cours. Terminez-les avant d'en accepter de nouveaux.";
            var i18nTexts = new Dictionary<uint, string>
            {
                [(uint)BOARD_MESSAGE_BUSY] = message,
                [(uint)BOARD_REPLY_LEAVE] = "D'accord"
            };

            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                new NpcDialogOverlayPacket.OverlayReply(
                    1,
                    BOARD_REPLY_LEAVE,
                    "D'accord",
                    new JObject { ["type"] = "end" },
                    true
                )
            };

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:busy",
                BOARD_MESSAGE_BUSY,
                message,
                replies,
                i18nTexts
            );
        }

        /// <summary>
        /// Build error dialog
        /// </summary>
        private static NpcDialogOverlayPacket BuildErrorDialog(Npc npc, string message)
        {
            var i18nTexts = new Dictionary<uint, string>
            {
                [(uint)BOARD_MESSAGE_ERROR] = message,
                [(uint)BOARD_REPLY_LEAVE] = "D'accord"
            };

            var replies = new List<NpcDialogOverlayPacket.OverlayReply>
            {
                new NpcDialogOverlayPacket.OverlayReply(
                    1,
                    BOARD_REPLY_LEAVE,
                    "D'accord",
                    new JObject { ["type"] = "end" },
                    true
                )
            };

            return NpcDialogOverlayPacket.CreateDynamic(
                npc.Template.Id,
                "bounty_board:error",
                BOARD_MESSAGE_ERROR,
                message,
                replies,
                i18nTexts
            );
        }

        private static string BuildMainMessage(Character character, List<BountySlotRecord> availableSlots,
            List<BountySlotRecord> activeTurnIns, bool isWorldScope = false)
        {
            var reputationLine = BuildReputationLine(character);
            string baseLine;
            if (activeTurnIns.Count > 0 && availableSlots.Count > 0)
                baseLine = isWorldScope
                    ? "J'ai des récompenses à remettre et de nouvelles destinations à proposer."
                    : "J'ai des récompenses à remettre et de nouveaux contrats à proposer.";
            else if (activeTurnIns.Count > 0)
                baseLine = "J'ai des récompenses à remettre.";
            else if (isWorldScope)
                baseLine = "Voici les destinations du monde des Douze qui recrutent en ce moment.";
            else
                baseLine = "Voici les contrats disponibles dans cette zone.";

            return string.IsNullOrWhiteSpace(reputationLine)
                ? baseLine
                : baseLine + "\n" + reputationLine;
        }

        /// <summary>
        /// SOLOFUS: destination-forward title for world-scope (city board) contracts.
        /// The contract's effective sub-area carries the destination, so the card is
        /// titled by the zone the player will travel to ("Chasse — Plaine de Cania").
        /// </summary>
        internal static string GetDestinationTitle(BountySlotRecord slot)
        {
            if (slot == null)
                return string.Empty;

            try
            {
                var subArea = World.Instance.GetSubArea(slot.EffectiveSubAreaId);
                var name = BountyQuestBridge.ResolveLocalizedTargetName(subArea?.Record?.NameId ?? 0)
                    ?? BountyQuestBridge.ResolveLocalizedTargetName(subArea?.Area?.Record?.NameId ?? 0);
                return string.IsNullOrWhiteSpace(name) ? string.Empty : name;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string PrefixDestinationTitle(string replyText, BountySlotRecord slot, bool isWorldScope)
        {
            if (!isWorldScope)
                return replyText;

            var destinationTitle = GetDestinationTitle(slot);
            return string.IsNullOrEmpty(destinationTitle)
                ? replyText
                : destinationTitle + " - " + replyText;
        }

        private static string BuildReputationLine(Character character)
        {
            if (character?.Map?.SubArea == null)
                return string.Empty;

            var progress = BountyReputationService.GetProgress(character, character.Map.SubArea.Id);
            var bonus = BountyReputationService.GetRewardBonusPercent(progress.Rank);
            var zoneNameId = character.Map.SubArea.Record != null ? character.Map.SubArea.Record.NameId : 0;
            var zoneName = GetLocalizedName(zoneNameId, "Zone");
            return $"{zoneName} - Rang {progress.Rank} - Bonus de récompense : +{bonus} %";
        }

        internal static string GetTurnInReplyText(BountySlotRecord slot)
        {
            var verb = slot.ObjectiveTypeEnum == BountyObjectiveType.CraftItems ? "Livrer" : "Déposer";
            var targets = slot.Targets;
            if (targets.Count > 0)
            {
                var parts = targets.Select(target =>
                    $"{GetItemName(target.MonsterId)} ({(target.IsComplete ? "OK" : target.CurrentCount + "/" + target.TargetCount)})");
                return $"{verb} {string.Join(" + ", parts)}";
            }

            return $"{verb} {GetItemName(slot.TargetId)} ({slot.CurrentCount}/{slot.TargetCount})";
        }

        private static string GetSlotDescription(BountySlotRecord slot)
        {
            switch (slot.ObjectiveTypeEnum)
            {
                case BountyObjectiveType.HarvestItems:
                    return $"Récolter {GetItemTargetsDescription(slot)}";
                case BountyObjectiveType.CraftItems:
                    return $"Fabriquer {GetItemTargetsDescription(slot)}";
                case BountyObjectiveType.DefeatDungeon:
                    return $"Vaincre le gardien de {GetDungeonDisplayName(slot.TargetId)}";
                case BountyObjectiveType.PvpHunt:
                    return GetPvpHuntDescription(slot);
                case BountyObjectiveType.PvpKolizeum1v1:
                    return "Gagner un Kolizeum 1v1";
                case BountyObjectiveType.PvpKolizeum3v3:
                    return "Gagner un Kolizeum 3v3";
                default:
                    return GetMonsterTargetsDescription(slot);
            }
        }

        private static string GetPvpHuntDescription(BountySlotRecord slot)
        {
            var targetName = BountyPvpTargetManager.GetTargetForSlot(slot.Id)?.TargetName
                ?? slot.PendingPvpTarget?.TargetName
                ?? "Inconnu";
            return $"Abattre la cible suivante : {targetName}";
        }

        private static string GetItemTargetsDescription(BountySlotRecord slot)
        {
            var targets = slot.Targets;
            if (targets.Count > 0)
            {
                return string.Join(" + ", targets.Select(target =>
                    $"{target.TargetCount}x {GetItemName(target.MonsterId)}"));
            }

            return $"{slot.TargetCount}x {GetItemName(slot.TargetId)}";
        }

        private static string GetDungeonDisplayName(int dungeonId)
        {
            var dungeons = BountySlotManager.Instance.GetAllDungeons();
            var dungeon = dungeons?.FirstOrDefault(d => d.Id == dungeonId);
            if (dungeon != null && dungeon.NameId > 0)
            {
                var name = GetLocalizedName((uint)dungeon.NameId, "");
                if (!IsMissingDisplayName(name))
                    return name;
            }
            return $"Donjon #{dungeonId}";
        }

        private static string GetMonsterTargetsDescription(BountySlotRecord slot)
        {
            var targets = slot.Targets;
            if (targets.Count > 1)
            {
                var targetNames = new List<string>();
                foreach (var target in targets)
                {
                    targetNames.Add($"{target.TargetCount}x {GetMonsterName(target.MonsterId)}");
                }
                return string.Join(" + ", targetNames);
            }

            if (targets.Count == 1)
            {
                var target = targets[0];
                return $"{target.TargetCount}x {GetMonsterName(target.MonsterId)}";
            }

            return $"{slot.TargetCount}x {GetMonsterName(slot.TargetId)}";
        }

        private static string GetItemName(int itemId)
        {
            var template = ItemManager.Instance != null ? ItemManager.Instance.TryGetTemplate(itemId) : null;
            return GetLocalizedName(template != null ? template.NameId : 0, "objet");
        }

        private static string GetMonsterName(int monsterId)
        {
            MonsterTemplate monster = null;
            try
            {
                if (MonsterManager.Instance != null)
                    monster = MonsterManager.Instance.GetTemplate(monsterId);
            }
            catch (NullReferenceException)
            {
            }
            return GetLocalizedName(monster != null ? monster.NameId : 0, "monstre");
        }

        private static bool IsMissingDisplayName(string name)
        {
            return string.IsNullOrWhiteSpace(name)
                || name.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetLocalizedName(uint nameId, string fallback)
        {
            if (nameId == 0 || TextManager.Instance == null)
                return fallback;
            var french = TextEncodingRepair.NormalizeVisibleText(
                TextManager.Instance.GetText(nameId, Languages.French));
            if (!IsMissingDisplayName(french))
                return french;
            var english = TextEncodingRepair.NormalizeVisibleText(
                TextManager.Instance.GetText(nameId, Languages.English));
            if (!IsMissingDisplayName(english))
                return english;
            return fallback;
        }

        private static string FormatKamas(ulong amount)
        {
            return string.Format(CultureInfo.GetCultureInfo("fr-FR"), "{0:N0}", amount);
        }

        private static string GetContractKindTag(BountyContractKind kind)
        {
            return string.Empty;
        }

        private static string GetRarityTag(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return "Prime commune : ";
                case BountyRarity.Rare: return "Prime rare : ";
                case BountyRarity.Epic: return "Prime épique : ";
                case BountyRarity.Legendary: return "Prime légendaire : ";
                default: return "Prime : ";
            }
        }

        private static string GetTreasureName(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Common: return "Trésor poussiéreux";
                case BountyRarity.Rare: return "Trésor modeste";
                case BountyRarity.Epic: return "Trésor radieux";
                case BountyRarity.Legendary: return "Trésor légendaire";
                default: return "Trésor";
            }
        }

        private static string GetBoardModeLabel(BountyBoardMode mode)
        {
            switch (mode)
            {
                case BountyBoardMode.Hunting: return "Primes de chasse";
                case BountyBoardMode.Gathering: return "Réquisitions de ressources";
                case BountyBoardMode.Crafting: return "Commandes d'atelier";
                case BountyBoardMode.PvP: return "Primes de guerre";
                case BountyBoardMode.Mixed: return "Mandats variés";
                default: return "Contrats";
            }
        }

        /// <summary>
        /// Build the structured <c>card</c> object injected into <c>actionJson</c>
        /// so the client can render a self-contained bounty card without parsing
        /// the flat <c>resolvedText</c>. Kept side-effect free and testable.
        /// </summary>
        /// <param name="slot">The bounty slot to describe.</param>
        /// <param name="reward">The resolved completion reward (kamas/xp).</param>
        /// <param name="isTurnIn">True for an active contract awaiting resource turn-in.</param>
        /// <param name="objectiveType">Objective type label (e.g. "HarvestItems").</param>
        /// <param name="objective">Resolved short objective text (e.g. "Rapporter 5x Blé").</param>
        /// <param name="progress">Turn-in progress label, or null for accept contracts.</param>
        /// <returns>A <see cref="JObject"/> with rarity/kind/objective/rewards/progress.</returns>
        internal static JObject BuildCardJson(BountySlotRecord slot, BountyCompletionReward reward,
            bool isTurnIn, string objectiveType, string objective, string progress, string cardKind = null)
        {
            var treasure = isTurnIn ? null : GetTreasureName(slot.Rarity);
            var card = new JObject
            {
                ["rarity"] = slot.Rarity.ToString(),
                ["kind"] = !string.IsNullOrEmpty(cardKind) ? cardKind : (isTurnIn ? "turnin" : "accept"),
                ["objective"] = objective ?? string.Empty,
                ["objectiveType"] = objectiveType ?? slot.ObjectiveTypeEnum.ToString(),
                ["targets"] = BuildCardTargets(slot),
                ["zone"] = GetDestinationTitle(slot),
                ["zoneSubAreaId"] = slot.EffectiveSubAreaId,
                ["milestone"] = slot.IsCycleMilestone,
                ["seriesBatch"] = slot.SeriesBatch,
                ["seriesFinal"] = slot.IsHuntingSeriesFinal,
                ["seriesLabel"] = GetHuntingSeriesLabel(slot).Trim(),
                ["mission"] = slot.IsHuntingSeries
                    ? (slot.IsHuntingSeriesFinal ? "L'épreuve du donjon"
                        : slot.DisplayName != null && slot.DisplayName.StartsWith(BountyCampaign.GetMissionName(slot.Slot), StringComparison.Ordinal)
                            ? BountyCampaign.GetMissionName(slot.Slot) : "Mission de chasse") : null
            };
            if (slot.IsCycleMilestone)
                card["checkpoint"] = slot.CycleCheckpoint == (int)BountyCycleCheckpoint.Finale ? "finale" : "special";
            var rewards = new JObject
            {
                ["kamas"] = reward.Kamas,
                ["xp"] = reward.Experience
            };
            if (!string.IsNullOrEmpty(treasure))
                rewards["treasure"] = treasure;
            card["rewards"] = rewards;
            if (!string.IsNullOrEmpty(progress))
                card["progress"] = progress;
            return card;
        }

        private static string GetHuntingSeriesLabel(BountySlotRecord slot)
        {
            if (slot == null)
                return string.Empty;

            if (slot.IsHuntingSeriesFinal)
                return "FINALE";
            if (slot.IsHuntingSeries)
                return "CHAPITRE " + slot.SeriesBatch;
            return string.Empty;
        }

        private static JArray BuildCardTargets(BountySlotRecord slot)
        {
            var targets = new JArray();
            var kind = GetCardTargetKind(slot?.ObjectiveTypeEnum ?? BountyObjectiveType.DefeatMonsters);
            if (slot == null || kind == null)
                return targets;

            var slotTargets = slot.Targets;
            if (slotTargets == null || slotTargets.Count == 0)
            {
                if (slot.TargetId > 0)
                {
                    targets.Add(BuildCardTarget(slot.TargetId, kind, slot.TargetCount, slot.CurrentCount));
                }

                return targets;
            }

            foreach (var target in slotTargets.Where(target => target != null && target.MonsterId > 0))
            {
                targets.Add(BuildCardTarget(target.MonsterId, kind, target.TargetCount, target.CurrentCount));
            }

            return targets;
        }

        private static JObject BuildCardTarget(int id, string kind, int count, int current)
        {
            var target = new JObject
            {
                ["id"] = id,
                ["kind"] = kind,
                ["count"] = count,
                ["current"] = current
            };
            if (kind == "item")
            {
                target["name"] = GetItemName(id);
                var item = ItemManager.Instance != null ? ItemManager.Instance.TryGetTemplate(id) : null;
                if (item != null)
                    target["iconId"] = item.IconId;
            }
            else if (kind == "monster")
            {
                MonsterTemplate monster = null;
                try
                {
                    if (MonsterManager.Instance != null)
                        monster = MonsterManager.Instance.GetTemplate(id);
                }
                catch (NullReferenceException)
                {
                }
                target["name"] = GetMonsterName(id);
            }

            return target;
        }

        private static string GetCardTargetKind(BountyObjectiveType objectiveType)
        {
            switch (objectiveType)
            {
                case BountyObjectiveType.DefeatMonsters:
                    return "monster";
                case BountyObjectiveType.HarvestItems:
                case BountyObjectiveType.CraftItems:
                    return "item";
                default:
                    return null;
            }
        }

        /// <summary>
        /// Resolve the short progress label shown on a turn-in card.
        /// Single target: "3/5". Multi target: "OK 2/3" (completed / total).
        /// </summary>
        private static string GetTurnInProgressLabel(BountySlotRecord slot)
        {
            var targets = slot.Targets;
            if (targets == null || targets.Count == 0)
                return slot.TargetCount > 0
                    ? slot.CurrentCount + "/" + slot.TargetCount
                    : null;

            if (targets.Count == 1)
            {
                var t = targets[0];
                return t.CurrentCount + "/" + t.TargetCount;
            }

            var completed = targets.Count(t => t.IsComplete);
            return "OK " + completed + "/" + targets.Count;
        }
    }
}

using System;
using System.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Centralized structured logging for reply parsers
    /// Feature: 001-npc-overlay-migration (Phase 10 - T077)
    /// Purpose: Track ActionJson execution for monitoring dashboard
    /// </summary>
    public static class ReplyParserLogger
    {
        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Log successful action execution (DEBUG level)
        /// Metric: npc_overlay.actionjson.success_count
        /// </summary>
        public static void LogSuccess(string actionType, Character character, NpcDialog dialog, string sceneKey = null)
        {
            var npcId = dialog?.Npc?.Template?.Id ?? 0;
            var charId = character?.Id ?? 0;
            var charName = character?.Name ?? "<unknown>";
            var scene = sceneKey ?? "<unknown>";

            logger.Debug($"[ActionJson] ? SUCCESS: {actionType} | Npc={npcId}, Scene='{scene}', Character={charId}({charName})");
        }

        /// <summary>
        /// Log action execution error (ERROR level with structured properties)
        /// Metric: npc_overlay.actionjson.execution_error_count
        /// </summary>
        public static void LogError(string actionType, Character character, NpcDialog dialog, string reason, Exception ex = null, string actionJson = null)
        {
            var npcId = dialog?.Npc?.Template?.Id ?? 0;
            var charId = character?.Id ?? 0;
            var charName = character?.Name ?? "<unknown>";

            var logEvent = new LogEventInfo(LogLevel.Error, logger.Name, $"[ActionJson] Execution Error: {reason}");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["ErrorType"] = "execution_failure";
            logEvent.Properties["NpcTemplateId"] = npcId;
            logEvent.Properties["CharacterId"] = charId;
            logEvent.Properties["CharacterName"] = charName;
            logEvent.Properties["ActionType"] = actionType;
            logEvent.Properties["Reason"] = reason;

            if (!string.IsNullOrEmpty(actionJson))
                logEvent.Properties["ActionJson"] = actionJson;

            if (ex != null)
            {
                logEvent.Properties["ExceptionType"] = ex.GetType().Name;
                logEvent.Properties["ExceptionMessage"] = ex.Message;
                logEvent.Exception = ex;
            }

            logger.Log(logEvent);

            if (ex != null)
                logger.Error(ex, $"[ActionJson] ?? EXECUTION ERROR: {actionType} failed | Npc={npcId}, Character={charId}({charName}) | Reason: {reason}");
            else
                logger.Error($"[ActionJson] ?? EXECUTION ERROR: {actionType} failed | Npc={npcId}, Character={charId}({charName}) | Reason: {reason}");
        }

        /// <summary>
        /// Log missing parameter (WARN level)
        /// </summary>
        public static void LogMissingParameter(string actionType, string parameterName, Character character, NpcDialog dialog, string actionJson = null)
        {
            var npcId = dialog?.Npc?.Template?.Id ?? 0;
            var charId = character?.Id ?? 0;
            var charName = character?.Name ?? "<unknown>";

            logger.Warn($"[ActionJson] ?? Missing parameter '{parameterName}' in {actionType} | Npc={npcId}, Character={charId}({charName}){(actionJson != null ? $" | JSON={actionJson}" : "")}");
        }

        /// <summary>
        /// Log validation failure (WARN level)
        /// </summary>
        public static void LogValidationFailure(string actionType, string validationMessage, Character character, NpcDialog dialog, string actionJson = null)
        {
            var npcId = dialog?.Npc?.Template?.Id ?? 0;
            var charId = character?.Id ?? 0;
            var charName = character?.Name ?? "<unknown>";

            logger.Warn($"[ActionJson] ?? Validation failed: {validationMessage} | {actionType} | Npc={npcId}, Character={charId}({charName}){(actionJson != null ? $" | JSON={actionJson}" : "")}");
        }

        /// <summary>
        /// Log overlay payload diagnostics (INFO level)
        /// </summary>
        public static void LogOverlayDiagnostics(Character character, NpcDialogOverlayPacket packet)
        {
            if (packet == null)
                return;

            var charId = character?.Id ?? 0;
            var charName = character?.Name ?? "<unknown>";

            var logEvent = new LogEventInfo(LogLevel.Info, logger.Name, "[Overlay] Payload emitted");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["LogType"] = "overlay_payload";
            logEvent.Properties["NpcTemplateId"] = packet.NpcTemplateId;
            logEvent.Properties["SceneKey"] = packet.SceneKey ?? "<unknown>";
            logEvent.Properties["QuestState"] = packet.QuestState ?? "<unknown>";
            logEvent.Properties["PriorityApplied"] = packet.PriorityApplied;
            logEvent.Properties["ProfileId"] = packet.Metadata?.ProfileId ?? 0;
            logEvent.Properties["PublishedVersion"] = packet.Metadata?.PublishedVersion ?? "unpublished";
            logEvent.Properties["PublishedAt"] = packet.Metadata?.PublishedAtIso ?? string.Empty;
            logEvent.Properties["ReplyCount"] = packet.Replies?.Count ?? 0;
            logEvent.Properties["ConditionsMatched"] = packet.MatchedConditions != null
                ? string.Join(",", packet.MatchedConditions.Select(condition => condition.Type ?? "<unknown>"))
                : string.Empty;
            logEvent.Properties["CharacterId"] = charId;
            logEvent.Properties["CharacterName"] = charName;

            logger.Log(logEvent);

            logger.Info("[Overlay] Npc={0} Scene='{1}' QuestState={2} Priority={3} Character={4}({5}) Version={6}",
                packet.NpcTemplateId,
                packet.SceneKey ?? "<unknown>",
                packet.QuestState ?? "<unknown>",
                packet.PriorityApplied,
                charId,
                charName,
                packet.Metadata?.PublishedVersion ?? "unpublished");
        }
    }
}

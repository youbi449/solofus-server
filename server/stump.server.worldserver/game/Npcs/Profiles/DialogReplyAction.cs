using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Parses and executes ActionJson from dialog replies
    /// Feature: 001-npc-overlay-migration (Extended)
    /// </summary>
    public sealed class DialogReplyAction
    {
        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Logging context for structured logging and monitoring
        /// Used to track ActionJson parse failures in monitoring dashboard
        /// </summary>
        public sealed class LogContext
        {
            public int NpcTemplateId { get; set; }
            public string SceneKey { get; set; }
            public int ReplyId { get; set; }
            public int CharacterId { get; set; }
            public string CharacterName { get; set; }

            public override string ToString()
            {
                return $"Npc={NpcTemplateId}, Scene='{SceneKey}', Reply={ReplyId}, Character={CharacterId}({CharacterName})";
            }
        }

        public string Type { get; private set; }

        public int? QuestId { get; private set; }

        public JObject Raw { get; private set; }

        public static DialogReplyAction FromJson(string json)
        {
            var raw = ParseSafe(json);
            var type = raw.Value<string>("type") ?? "None";

            return new DialogReplyAction
            {
                Type = type,
                QuestId = raw["questId"]?.Type == JTokenType.Integer ? raw.Value<int?>("questId") : null,
                Raw = raw
            };
        }

        private static JObject ParseSafe(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new JObject();
            }

            try
            {
                var token = JToken.Parse(json);
                return token as JObject ?? new JObject();
            }
            catch
            {
                return new JObject();
            }
        }

        /// <summary>
        /// Executes the action defined in ActionJson
        /// </summary>
        /// <param name="character">Character executing the action</param>
        /// <param name="dialog">Current NPC dialog</param>
        /// <param name="actionJson">ActionJson string from database</param>
        /// <param name="context">Optional logging context for monitoring (NPC/Scene/Reply metadata)</param>
        /// <returns>True if action executed successfully</returns>
        public static bool Execute(Character character, NpcDialog dialog, string actionJson, LogContext context = null)
        {
            if (character == null)
                throw new ArgumentNullException(nameof(character));

            if (dialog == null)
                throw new ArgumentNullException(nameof(dialog));

            // Build context if not provided
            if (context == null)
            {
                context = new LogContext
                {
                    NpcTemplateId = dialog.Npc?.Template?.Id ?? 0,
                    SceneKey = "<unknown>",
                    ReplyId = 0,
                    CharacterId = character.Id,
                    CharacterName = character.Name
                };
            }

            // Parse ActionJson
            var parsed = ParseSafe(actionJson);
            if (parsed == null || !parsed.HasValues)
            {
                LogParseError("ActionJson parse failed (empty or invalid JSON)", context, actionJson, null);
                return ExecuteFallback(character, dialog, context);
            }

            // Get action type
            var actionType = parsed["type"]?.ToString();
            if (string.IsNullOrEmpty(actionType))
            {
                LogParseError("ActionJson 'type' field is missing or empty", context, actionJson, null);
                return ExecuteFallback(character, dialog, context);
            }

            // Get parser from registry
            var parser = DialogReplyActionRegistry.Get(actionType);
            if (parser == null)
            {
                LogParseError($"No parser registered for action type '{actionType}'", context, actionJson, actionType);
                return ExecuteFallback(character, dialog, context);
            }

            // Validate parser can handle this action
            if (!parser.CanParse(parsed))
            {
                LogParseError($"Parser '{actionType}' rejected ActionJson (CanParse=false)", context, actionJson, actionType);
                return ExecuteFallback(character, dialog, context);
            }

            // Execute action
            try
            {
                parser.Execute(character, dialog, parsed);
                LogActionSuccess(actionType, context);
                return true;
            }
            catch (Exception ex)
            {
                LogExecutionError(actionType, context, actionJson, ex);
                return ExecuteFallback(character, dialog, context);
            }
        }

        /// <summary>
        /// Fallback action: closes the dialog gracefully
        /// </summary>
        private static bool ExecuteFallback(Character character, NpcDialog dialog, LogContext context)
        {
            try
            {
                dialog.Close();
                logger.Info($"[ActionJson] Fallback executed (dialog closed). {context}");
                return true;
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"[ActionJson] Failed to execute fallback (close dialog). {context}");
                return false;
            }
        }

        /// <summary>
        /// Log structured parse error for monitoring dashboard
        /// Metric: npc_overlay.actionjson.parse_error_count
        /// </summary>
        private static void LogParseError(string reason, LogContext context, string actionJson, string actionType)
        {
            // Structured properties for NLog dashboard/filtering
            var logEvent = new NLog.LogEventInfo(NLog.LogLevel.Error, logger.Name, $"[ActionJson] Parse Error: {reason}");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["ErrorType"] = "parse_failure";
            logEvent.Properties["NpcTemplateId"] = context.NpcTemplateId;
            logEvent.Properties["SceneKey"] = context.SceneKey ?? "<unknown>";
            logEvent.Properties["ReplyId"] = context.ReplyId;
            logEvent.Properties["CharacterId"] = context.CharacterId;
            logEvent.Properties["CharacterName"] = context.CharacterName ?? "<unknown>";
            logEvent.Properties["ActionType"] = actionType ?? "<missing>";
            logEvent.Properties["ActionJson"] = actionJson ?? "<null>";
            logEvent.Properties["Reason"] = reason;

            logger.Log(logEvent);

            // Also log human-readable message
            logger.Error($"[ActionJson] ❌ PARSE ERROR: {reason} | {context} | ActionType='{actionType ?? "<missing>"}' | JSON={actionJson ?? "<null>"}");
        }

        /// <summary>
        /// Log execution error for monitoring
        /// Metric: npc_overlay.actionjson.execution_error_count
        /// </summary>
        private static void LogExecutionError(string actionType, LogContext context, string actionJson, Exception ex)
        {
            var logEvent = new NLog.LogEventInfo(NLog.LogLevel.Error, logger.Name, $"[ActionJson] Execution Error: {ex.Message}");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["ErrorType"] = "execution_failure";
            logEvent.Properties["NpcTemplateId"] = context.NpcTemplateId;
            logEvent.Properties["SceneKey"] = context.SceneKey ?? "<unknown>";
            logEvent.Properties["ReplyId"] = context.ReplyId;
            logEvent.Properties["CharacterId"] = context.CharacterId;
            logEvent.Properties["ActionType"] = actionType;
            logEvent.Properties["ActionJson"] = actionJson;
            logEvent.Properties["ExceptionType"] = ex.GetType().Name;
            logEvent.Properties["ExceptionMessage"] = ex.Message;

            logger.Log(logEvent);

            logger.Error(ex, $"[ActionJson] ⚠️ EXECUTION ERROR: {actionType} failed | {context} | JSON={actionJson}");
        }

        /// <summary>
        /// Log successful action execution (DEBUG level)
        /// Metric: npc_overlay.actionjson.success_count
        /// </summary>
        private static void LogActionSuccess(string actionType, LogContext context)
        {
            logger.Debug($"[ActionJson] ✅ SUCCESS: {actionType} | {context}");
        }
    }
}

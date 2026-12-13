using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Central executor for NPC dialog reply actions - NO LEGACY DEPENDENCIES
    /// Feature: 001-npc-overlay-migration (Phase 10 - High Priority)
    /// 
    /// This executor is a clean implementation that:
    /// 1. Uses ONLY the new overlay system (NpcProfileCache, dialog_replies table)
    /// 2. Delegates to registered parsers via DialogReplyActionRegistry
    /// 3. Provides comprehensive error handling and fallback mechanisms
    /// 4. Supports structured logging for monitoring dashboard
    /// 5. Is fully testable and maintainable
    /// 
    /// Replaces: Legacy NpcReply system (Database.Npcs.Replies.NpcReplyRecord)
    /// </summary>
    public sealed class DialogReplyExecutor
    {
        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Singleton instance for centralized access
        /// </summary>
        public static DialogReplyExecutor Instance { get; } = new DialogReplyExecutor();

        private DialogReplyExecutor()
        {
            // Private constructor for singleton pattern
        }

        /// <summary>
        /// Execution context for structured logging and monitoring
        /// </summary>
        public sealed class ExecutionContext
        {
            public int NpcTemplateId { get; set; }
            public string SceneKey { get; set; }
            public int ReplyId { get; set; }
            public int ReplyRuntimeId { get; set; }
            public int CharacterId { get; set; }
            public string CharacterName { get; set; }
            public string ActionType { get; set; }
            public string ActionJson { get; set; }

            public override string ToString()
            {
                return $"Npc={NpcTemplateId}, Scene='{SceneKey}', Reply={ReplyId}(Runtime={ReplyRuntimeId}), " +
                       $"Character={CharacterId}({CharacterName}), Action={ActionType}";
            }
        }

        /// <summary>
        /// Execution result containing success status and optional error information
        /// </summary>
        public sealed class ExecutionResult
        {
            public bool Success { get; set; }
            public string ErrorReason { get; set; }
            public Exception Exception { get; set; }
            public string ActionType { get; set; }
            public bool FallbackExecuted { get; set; }

            public static ExecutionResult Successful(string actionType)
            {
                return new ExecutionResult
                {
                    Success = true,
                    ActionType = actionType,
                    FallbackExecuted = false
                };
            }

            public static ExecutionResult Failed(string actionType, string reason, Exception ex = null)
            {
                return new ExecutionResult
                {
                    Success = false,
                    ActionType = actionType,
                    ErrorReason = reason,
                    Exception = ex,
                    FallbackExecuted = false
                };
            }

            public static ExecutionResult Fallback(string actionType, string originalReason, Exception ex = null)
            {
                return new ExecutionResult
                {
                    Success = true, // Fallback succeeded (dialog closed gracefully)
                    ActionType = actionType,
                    ErrorReason = originalReason,
                    Exception = ex,
                    FallbackExecuted = true
                };
            }
        }

        /// <summary>
        /// Executes a dialog reply action with comprehensive error handling
        /// </summary>
        /// <param name="character">Character executing the reply</param>
        /// <param name="dialog">Current NPC dialog</param>
        /// <param name="reply">Reply object from overlay system</param>
        /// <returns>Execution result indicating success/failure</returns>
        public ExecutionResult Execute(Character character, NpcDialog dialog, NpcDialogReply reply)
        {
            if (character == null)
                throw new ArgumentNullException(nameof(character));

            if (dialog == null)
                throw new ArgumentNullException(nameof(dialog));

            if (reply == null)
                throw new ArgumentNullException(nameof(reply));

            // Build execution context for logging
            var context = new ExecutionContext
            {
                NpcTemplateId = dialog.Npc?.Template?.Id ?? 0,
                SceneKey = dialog.CurrentOverlaySceneKey ?? "<unknown>",
                ReplyId = reply.Id,
                ReplyRuntimeId = reply.RuntimeId,
                CharacterId = character.Id,
                CharacterName = character.Name,
                ActionType = reply.Action?.Type ?? "<missing>",
                ActionJson = reply.Action?.Raw?.ToString() ?? "<null>"
            };

            return ExecuteInternal(character, dialog, reply.Action, context);
        }

        /// <summary>
        /// Executes a dialog reply action using ActionJson string directly
        /// </summary>
        /// <param name="character">Character executing the reply</param>
        /// <param name="dialog">Current NPC dialog</param>
        /// <param name="actionJson">ActionJson string from database</param>
        /// <param name="sceneKey">Optional scene key for context</param>
        /// <param name="replyId">Optional reply ID for context</param>
        /// <returns>Execution result indicating success/failure</returns>
        public ExecutionResult ExecuteFromJson(
            Character character, 
            NpcDialog dialog, 
            string actionJson, 
            string sceneKey = null,
            int replyId = 0)
        {
            if (character == null)
                throw new ArgumentNullException(nameof(character));

            if (dialog == null)
                throw new ArgumentNullException(nameof(dialog));

            // Parse ActionJson
            var action = DialogReplyAction.FromJson(actionJson);

            // Build execution context
            var context = new ExecutionContext
            {
                NpcTemplateId = dialog.Npc?.Template?.Id ?? 0,
                SceneKey = sceneKey ?? dialog.CurrentOverlaySceneKey ?? "<unknown>",
                ReplyId = replyId,
                ReplyRuntimeId = 0,
                CharacterId = character.Id,
                CharacterName = character.Name,
                ActionType = action.Type ?? "<missing>",
                ActionJson = actionJson ?? "<null>"
            };

            return ExecuteInternal(character, dialog, action, context);
        }

        /// <summary>
        /// Internal execution logic with parser delegation and error handling
        /// </summary>
        private ExecutionResult ExecuteInternal(
            Character character, 
            NpcDialog dialog, 
            DialogReplyAction action, 
            ExecutionContext context)
        {
            // Validate action exists
            if (action == null || action.Raw == null || !action.Raw.HasValues)
            {
                LogParseError("ActionJson is null or empty", context);
                return ExecuteFallbackAndReturn(character, dialog, context, "Empty ActionJson");
            }

            // Validate action type
            var actionType = action.Type;
            if (string.IsNullOrEmpty(actionType))
            {
                LogParseError("ActionJson 'type' field is missing or empty", context);
                return ExecuteFallbackAndReturn(character, dialog, context, "Missing action type");
            }

            // Update context with confirmed action type
            context.ActionType = actionType;

            // Get parser from registry
            var parser = DialogReplyActionRegistry.Get(actionType);
            if (parser == null)
            {
                LogParseError($"No parser registered for action type '{actionType}'", context);
                return ExecuteFallbackAndReturn(character, dialog, context, $"Parser not found: {actionType}");
            }

            // Validate parser can handle this action
            if (!parser.CanParse(action.Raw))
            {
                LogParseError($"Parser '{actionType}' rejected ActionJson (CanParse=false)", context);
                return ExecuteFallbackAndReturn(character, dialog, context, $"Parser validation failed: {actionType}");
            }

            // Execute action via parser
            try
            {
                parser.Execute(character, dialog, action.Raw);
                LogActionSuccess(context);
                return ExecutionResult.Successful(actionType);
            }
            catch (Exception ex)
            {
                LogExecutionError(context, ex);
                return ExecuteFallbackAndReturn(character, dialog, context, "Parser execution threw exception", ex);
            }
        }

        /// <summary>
        /// Executes fallback action (closes dialog gracefully) and returns fallback result
        /// </summary>
        private ExecutionResult ExecuteFallbackAndReturn(
            Character character, 
            NpcDialog dialog, 
            ExecutionContext context, 
            string reason,
            Exception ex = null)
        {
            try
            {
                dialog.Close();
                logger.Info($"[DialogReplyExecutor] Fallback executed (dialog closed). {context}");
                return ExecutionResult.Fallback(context.ActionType, reason, ex);
            }
            catch (Exception fallbackEx)
            {
                logger.Error(fallbackEx, $"[DialogReplyExecutor] Fallback failed (cannot close dialog). {context}");
                return ExecutionResult.Failed(context.ActionType, $"Fallback failed: {fallbackEx.Message}", fallbackEx);
            }
        }

        #region Structured Logging

        /// <summary>
        /// Log structured parse error for monitoring dashboard
        /// Metric: npc_overlay.actionjson.parse_error_count
        /// </summary>
        private void LogParseError(string reason, ExecutionContext context)
        {
            var logEvent = new LogEventInfo(LogLevel.Error, logger.Name, $"[DialogReplyExecutor] Parse Error: {reason}");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["ErrorType"] = "parse_failure";
            logEvent.Properties["NpcTemplateId"] = context.NpcTemplateId;
            logEvent.Properties["SceneKey"] = context.SceneKey ?? "<unknown>";
            logEvent.Properties["ReplyId"] = context.ReplyId;
            logEvent.Properties["ReplyRuntimeId"] = context.ReplyRuntimeId;
            logEvent.Properties["CharacterId"] = context.CharacterId;
            logEvent.Properties["CharacterName"] = context.CharacterName ?? "<unknown>";
            logEvent.Properties["ActionType"] = context.ActionType ?? "<missing>";
            logEvent.Properties["ActionJson"] = context.ActionJson ?? "<null>";
            logEvent.Properties["Reason"] = reason;

            logger.Log(logEvent);

            logger.Error($"[DialogReplyExecutor] ❌ PARSE ERROR: {reason} | {context}");
        }

        /// <summary>
        /// Log execution error for monitoring
        /// Metric: npc_overlay.actionjson.execution_error_count
        /// </summary>
        private void LogExecutionError(ExecutionContext context, Exception ex)
        {
            var logEvent = new LogEventInfo(LogLevel.Error, logger.Name, $"[DialogReplyExecutor] Execution Error: {ex.Message}");
            logEvent.Properties["Feature"] = "npc-overlay";
            logEvent.Properties["ErrorType"] = "execution_failure";
            logEvent.Properties["NpcTemplateId"] = context.NpcTemplateId;
            logEvent.Properties["SceneKey"] = context.SceneKey ?? "<unknown>";
            logEvent.Properties["ReplyId"] = context.ReplyId;
            logEvent.Properties["ReplyRuntimeId"] = context.ReplyRuntimeId;
            logEvent.Properties["CharacterId"] = context.CharacterId;
            logEvent.Properties["CharacterName"] = context.CharacterName ?? "<unknown>";
            logEvent.Properties["ActionType"] = context.ActionType;
            logEvent.Properties["ActionJson"] = context.ActionJson;
            logEvent.Properties["ExceptionType"] = ex.GetType().Name;
            logEvent.Properties["ExceptionMessage"] = ex.Message;

            logger.Log(logEvent);

            logger.Error(ex, $"[DialogReplyExecutor] ⚠️ EXECUTION ERROR: {context.ActionType} failed | {context}");
        }

        /// <summary>
        /// Log successful action execution (DEBUG level)
        /// Metric: npc_overlay.actionjson.success_count
        /// </summary>
        private void LogActionSuccess(ExecutionContext context)
        {
            logger.Debug($"[DialogReplyExecutor] ✅ SUCCESS: {context.ActionType} | {context}");
        }

        #endregion

        #region Batch Execution (Future Enhancement)

        /// <summary>
        /// Executes multiple reply actions in sequence (for future multi-action support)
        /// </summary>
        /// <param name="character">Character executing the replies</param>
        /// <param name="dialog">Current NPC dialog</param>
        /// <param name="replies">Collection of replies to execute</param>
        /// <returns>Array of execution results (one per reply)</returns>
        public ExecutionResult[] ExecuteBatch(Character character, NpcDialog dialog, params NpcDialogReply[] replies)
        {
            if (character == null)
                throw new ArgumentNullException(nameof(character));

            if (dialog == null)
                throw new ArgumentNullException(nameof(dialog));

            if (replies == null || replies.Length == 0)
                throw new ArgumentException("Replies array is null or empty", nameof(replies));

            var results = new ExecutionResult[replies.Length];

            for (int i = 0; i < replies.Length; i++)
            {
                var reply = replies[i];
                if (reply == null)
                {
                    results[i] = ExecutionResult.Failed("<null>", "Reply object is null");
                    continue;
                }

                results[i] = Execute(character, dialog, reply);

                // If execution failed and fallback was NOT successful, stop batch execution
                if (!results[i].Success && !results[i].FallbackExecuted)
                {
                    logger.Warn($"[DialogReplyExecutor] Batch execution stopped at index {i} due to failure: {results[i].ErrorReason}");
                    break;
                }
            }

            return results;
        }

        #endregion

        #region Validation Helpers

        /// <summary>
        /// Validates if an action type is supported (has a registered parser)
        /// </summary>
        /// <param name="actionType">Action type to validate</param>
        /// <returns>True if parser exists for this action type</returns>
        public bool IsActionSupported(string actionType)
        {
            if (string.IsNullOrEmpty(actionType))
                return false;

            return DialogReplyActionRegistry.IsRegistered(actionType);
        }

        /// <summary>
        /// Gets all supported action types from the registry
        /// </summary>
        /// <returns>Array of supported action type names</returns>
        public string[] GetSupportedActionTypes()
        {
            return DialogReplyActionRegistry.GetRegisteredTypes().ToArray();
        }

        /// <summary>
        /// Validates ActionJson structure without executing it
        /// </summary>
        /// <param name="actionJson">ActionJson string to validate</param>
        /// <param name="errorReason">Output parameter containing validation error if any</param>
        /// <returns>True if ActionJson is valid and can be executed</returns>
        public bool ValidateActionJson(string actionJson, out string errorReason)
        {
            errorReason = null;

            if (string.IsNullOrWhiteSpace(actionJson))
            {
                errorReason = "ActionJson is null or empty";
                return false;
            }

            // Try parsing JSON
            JObject parsed;
            try
            {
                var token = JToken.Parse(actionJson);
                parsed = token as JObject;
                if (parsed == null)
                {
                    errorReason = "ActionJson is not a valid JSON object";
                    return false;
                }
            }
            catch (Exception ex)
            {
                errorReason = $"ActionJson parse error: {ex.Message}";
                return false;
            }

            // Validate 'type' field exists
            var actionType = parsed["type"]?.ToString();
            if (string.IsNullOrEmpty(actionType))
            {
                errorReason = "ActionJson 'type' field is missing or empty";
                return false;
            }

            // Validate parser exists
            var parser = DialogReplyActionRegistry.Get(actionType);
            if (parser == null)
            {
                errorReason = $"No parser registered for action type '{actionType}'";
                return false;
            }

            // Validate parser accepts this JSON
            if (!parser.CanParse(parsed))
            {
                errorReason = $"Parser '{actionType}' rejected ActionJson (CanParse=false)";
                return false;
            }

            return true;
        }

        #endregion
    }
}

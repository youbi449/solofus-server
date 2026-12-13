using System;
using System.Collections.Generic;
using NLog;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Registry for mapping reply action types to their parsers
    /// Feature: 001-npc-overlay-migration
    /// Uses Strategy pattern with Dictionary for O(1) lookup performance
    /// </summary>
    public static class DialogReplyActionRegistry
    {
        private static readonly Dictionary<string, IReplyParser> m_parsers = new Dictionary<string, IReplyParser>(StringComparer.OrdinalIgnoreCase);
        private static readonly object m_lock = new object();

        /// <summary>
        /// Registers a parser for a specific action type
        /// </summary>
        /// <param name="actionType">Action type key (e.g., "quest", "shop", "bank")</param>
        /// <param name="parser">Parser instance to handle this action type</param>
        public static void Register(string actionType, IReplyParser parser)
        {
            if (string.IsNullOrEmpty(actionType))
                throw new ArgumentNullException(nameof(actionType));

            if (parser == null)
                throw new ArgumentNullException(nameof(parser));

            lock (m_lock)
            {
                if (m_parsers.ContainsKey(actionType))
                {
                    // Log warning about overwriting existing parser
                    logger.Warn($"Overwriting existing parser for action type: {actionType}");
                }

                m_parsers[actionType] = parser;
            }
        }

        /// <summary>
        /// Gets the parser for a specific action type
        /// </summary>
        /// <param name="actionType">Action type key</param>
        /// <returns>Parser instance, or null if not found</returns>
        public static IReplyParser Get(string actionType)
        {
            if (string.IsNullOrEmpty(actionType))
                return null;

            lock (m_lock)
            {
                return m_parsers.TryGetValue(actionType, out var parser) ? parser : null;
            }
        }

        /// <summary>
        /// Checks if a parser is registered for the given action type
        /// </summary>
        public static bool IsRegistered(string actionType)
        {
            if (string.IsNullOrEmpty(actionType))
                return false;

            lock (m_lock)
            {
                return m_parsers.ContainsKey(actionType);
            }
        }

        /// <summary>
        /// Gets all registered action types
        /// </summary>
        public static IEnumerable<string> GetRegisteredTypes()
        {
            lock (m_lock)
            {
                return new List<string>(m_parsers.Keys);
            }
        }

        /// <summary>
        /// Clears all registered parsers (for testing)
        /// </summary>
        internal static void Clear()
        {
            lock (m_lock)
            {
                m_parsers.Clear();
            }
        }

        private static readonly ILogger logger = LogManager.GetCurrentClassLogger();
    }
}

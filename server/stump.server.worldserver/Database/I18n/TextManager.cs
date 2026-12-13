using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Stump.Core.I18N;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;

namespace Stump.Server.WorldServer.Database.I18n
{
    public class TextManager : DataManager<TextManager>
    {
        public const string MissingTextPlaceholder = "(not found)";

        private const string LazyLoadEnvironmentVariable = "SOLOFUS_TEXTMANAGER_LAZY_LOAD";
        private Languages? m_defaultLanguages;
        private Dictionary<uint, LangText> m_texts = new Dictionary<uint, LangText>();
        private Dictionary<string, LangTextUi> m_textsUi = new Dictionary<string, LangTextUi>();
        private readonly object m_textsSync = new object();
        private readonly object m_textsUiSync = new object();
        private readonly Dictionary<uint, DateTime> m_missingTextIds = new Dictionary<uint, DateTime>();
        private readonly Dictionary<string, DateTime> m_missingUiTextIds = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Dictionary<uint, object> m_textLoadLocks = new Dictionary<uint, object>();
        private readonly Dictionary<string, object> m_uiTextLoadLocks = new Dictionary<string, object>(StringComparer.Ordinal);
        private static readonly TimeSpan MissingRetryDelay = TimeSpan.FromSeconds(30);

        public static bool LazyLoadEnabled { get; set; }
        public static TimeSpan DatabaseQueryTimeout { get; set; } = TimeSpan.FromSeconds(30);

        [Initialization(InitializationPass.First)]
        public override void Initialize()
        {
            var stopwatch = Stopwatch.StartNew();
            lock (m_textsSync)
            {
                m_texts = new Dictionary<uint, LangText>();
                m_missingTextIds.Clear();
                m_textLoadLocks.Clear();
            }

            lock (m_textsUiSync)
            {
                m_textsUi = new Dictionary<string, LangTextUi>();
                m_missingUiTextIds.Clear();
                m_uiTextLoadLocks.Clear();
            }

            if (IsLazyLoadEnabled())
            {
                Console.WriteLine($"[TextManager] Lazy i18n mode enabled; full langs/langs_ui preload skipped in {stopwatch.ElapsedMilliseconds} ms");
                return;
            }

            var texts = Database.Fetch<LangText>(LangTextRelator.FetchQuery).ToDictionary(entry => entry.Id);
            var textsUi = Database.Fetch<LangTextUi>(LangTextUiRelator.FetchQuery).ToDictionary(entry => entry.Name);

            lock (m_textsSync)
                m_texts = texts;
            lock (m_textsUiSync)
                m_textsUi = textsUi;

            Console.WriteLine($"[TextManager] Loaded {m_texts.Count} texts and {m_textsUi.Count} UI texts in {stopwatch.ElapsedMilliseconds} ms");
        }

        public void SetDefaultLanguage(Languages languages)
        {
            m_defaultLanguages = languages;
        }

        public Languages GetDefaultLanguage()
        {
            return m_defaultLanguages.HasValue ? m_defaultLanguages.Value : BaseServer.Settings.Language;
        }

        public string GetText(int id)
        {
            return GetText(id, GetDefaultLanguage());
        }

        public string GetText(int id, Languages lang)
        {
            return GetText((uint) id, lang);
        }

        public string GetText(uint id)
        {
            return GetText(id, GetDefaultLanguage());
        }

        public string GetText(uint id, Languages lang)
        {
            var record = GetOrReloadText(id);
            return record == null ? MissingTextPlaceholder : GetText(record, lang);
        }

        public string GetText(LangText record)
        {
            return GetText(record, GetDefaultLanguage());
        }

        public string GetText(LangText record, Languages lang)
        {
            switch (lang)
            {
                case Languages.English:
                    return record.English ?? MissingTextPlaceholder;
                case Languages.French:
                    return record.French ?? MissingTextPlaceholder;
                case Languages.German:
                    return record.German ?? MissingTextPlaceholder;
                case Languages.Spanish:
                    return record.Spanish ?? MissingTextPlaceholder;
                case Languages.Italian:
                    return record.Italian ?? MissingTextPlaceholder;
                case Languages.Japanish:
                    return record.Japanish ?? MissingTextPlaceholder;
                case Languages.Dutsh:
                    return record.Dutsh ?? MissingTextPlaceholder;
                case Languages.Portugese:
                    return record.Portugese ?? MissingTextPlaceholder;
                case Languages.Russish:
                    return record.Russish ?? MissingTextPlaceholder;
                default:
                    return MissingTextPlaceholder;
            }
        }

        public string GetUiText(string id)
        {
            return GetUiText(id, GetDefaultLanguage());
        }

        public string GetUiText(string id, Languages lang)
        {
            var record = GetOrReloadUiText(id);
            if (record == null)
                return MissingTextPlaceholder;

            switch (lang)
            {
                case Languages.English:
                    return record.English ?? MissingTextPlaceholder;
                case Languages.French:
                    return record.French ?? MissingTextPlaceholder;
                case Languages.German:
                    return record.German ?? MissingTextPlaceholder;
                case Languages.Spanish:
                    return record.Spanish ?? MissingTextPlaceholder;
                case Languages.Italian:
                    return record.Italian ?? MissingTextPlaceholder;
                case Languages.Japanish:
                    return record.Japanish ?? MissingTextPlaceholder;
                case Languages.Dutsh:
                    return record.Dutsh ?? MissingTextPlaceholder;
                case Languages.Portugese:
                    return record.Portugese ?? MissingTextPlaceholder;
                case Languages.Russish:
                    return record.Russish ?? MissingTextPlaceholder;
                default:
                    return MissingTextPlaceholder;
            }
        }

        public void InvalidateText(uint id)
        {
            lock (m_textsSync)
            {
                m_texts.Remove(id);
                m_missingTextIds.Remove(id);
                m_textLoadLocks.Remove(id);
            }
        }

        public bool HasCachedText(uint id)
        {
            if (id == 0)
                return false;

            lock (m_textsSync)
            {
                return m_texts.ContainsKey(id);
            }
        }

        private LangText GetOrReloadText(uint id)
        {
            LangText record;
            lock (m_textsSync)
            {
                if (m_texts.TryGetValue(id, out record))
                {
                    return record;
                }

                if (m_missingTextIds.TryGetValue(id, out var lastAttempt))
                {
                    if (DateTime.UtcNow - lastAttempt < MissingRetryDelay)
                    {
                        return null;
                    }
                }
            }

            var loadLock = GetTextLoadLock(id);
            try
            {
                lock (loadLock)
                {
                    lock (m_textsSync)
                    {
                        if (m_texts.TryGetValue(id, out record))
                            return record;

                        DateTime lastAttempt;
                        if (m_missingTextIds.TryGetValue(id, out lastAttempt)
                            && DateTime.UtcNow - lastAttempt < MissingRetryDelay)
                        {
                            return null;
                        }
                    }

                    record = ExecuteDb(() => Database.Query<LangText>("SELECT * FROM langs WHERE Id = @0", id).FirstOrDefault());

                    lock (m_textsSync)
                    {
                        if (record != null)
                        {
                            m_texts[id] = record;
                            m_missingTextIds.Remove(id);
                        }
                        else
                        {
                            m_missingTextIds[id] = DateTime.UtcNow;
                        }
                    }

                    return record;
                }
            }
            finally
            {
                ReleaseTextLoadLock(id, loadLock);
            }
        }

        private LangTextUi GetOrReloadUiText(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            LangTextUi record;
            lock (m_textsUiSync)
            {
                if (m_textsUi.TryGetValue(id, out record))
                    return record;

                DateTime lastAttempt;
                if (m_missingUiTextIds.TryGetValue(id, out lastAttempt)
                    && DateTime.UtcNow - lastAttempt < MissingRetryDelay)
                {
                    return null;
                }
            }

            var loadLock = GetUiTextLoadLock(id);
            try
            {
                lock (loadLock)
                {
                    lock (m_textsUiSync)
                    {
                        if (m_textsUi.TryGetValue(id, out record))
                            return record;

                        DateTime lastAttempt;
                        if (m_missingUiTextIds.TryGetValue(id, out lastAttempt)
                            && DateTime.UtcNow - lastAttempt < MissingRetryDelay)
                        {
                            return null;
                        }
                    }

                    record = ExecuteDb(() => Database.Query<LangTextUi>("SELECT * FROM langs_ui WHERE Name = @0", id).FirstOrDefault());

                    lock (m_textsUiSync)
                    {
                        if (record != null)
                        {
                            m_textsUi[id] = record;
                            m_missingUiTextIds.Remove(id);
                        }
                        else
                        {
                            m_missingUiTextIds[id] = DateTime.UtcNow;
                        }
                    }

                    return record;
                }
            }
            finally
            {
                ReleaseUiTextLoadLock(id, loadLock);
            }
        }

        private object GetTextLoadLock(uint id)
        {
            lock (m_textsSync)
            {
                object sync;
                if (!m_textLoadLocks.TryGetValue(id, out sync))
                {
                    sync = new object();
                    m_textLoadLocks[id] = sync;
                }

                return sync;
            }
        }

        private void ReleaseTextLoadLock(uint id, object sync)
        {
            lock (m_textsSync)
            {
                object current;
                if (m_textLoadLocks.TryGetValue(id, out current) && ReferenceEquals(current, sync))
                    m_textLoadLocks.Remove(id);
            }
        }

        private object GetUiTextLoadLock(string id)
        {
            lock (m_textsUiSync)
            {
                object sync;
                if (!m_uiTextLoadLocks.TryGetValue(id, out sync))
                {
                    sync = new object();
                    m_uiTextLoadLocks[id] = sync;
                }

                return sync;
            }
        }

        private void ReleaseUiTextLoadLock(string id, object sync)
        {
            lock (m_textsUiSync)
            {
                object current;
                if (m_uiTextLoadLocks.TryGetValue(id, out current) && ReferenceEquals(current, sync))
                    m_uiTextLoadLocks.Remove(id);
            }
        }

        private static bool IsLazyLoadEnabled()
        {
            if (LazyLoadEnabled)
                return true;

            var value = Environment.GetEnvironmentVariable(LazyLoadEnvironmentVariable);
            return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private T ExecuteDb<T>(Func<T> func)
        {
            var worldServer = Stump.Server.WorldServer.WorldServer.Instance;
            var ioPool = worldServer != null ? worldServer.IOTaskPool : null;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            using (var wait = new ManualResetEvent(false))
            {
                T result = default(T);
                Exception exception = null;

                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                    }
                    finally
                    {
                        wait.Set();
                    }
                });

                if (!wait.WaitOne(DatabaseQueryTimeout))
                {
                    throw new TimeoutException(string.Format(
                        "Timed out after {0:0.###} seconds while executing TextManager database query.",
                        DatabaseQueryTimeout.TotalSeconds));
                }

                if (exception != null)
                    ExceptionDispatchInfo.Capture(exception).Throw();

                return result;
            }
        }
    }
}

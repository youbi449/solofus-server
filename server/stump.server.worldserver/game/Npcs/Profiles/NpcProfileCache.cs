using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.ORM;
using Stump.Server.WorldServer.Database.Npcs.Profiles;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcProfileCache
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private sealed class CacheEntry
        {
            public CacheEntry(NpcDialogProfile profile)
            {
                Profile = profile;
                LastCheckedUtc = DateTime.UtcNow;
            }

            public NpcDialogProfile Profile { get; set; }

            public DateTime LastCheckedUtc { get; set; }
        }

        private readonly ConcurrentDictionary<int, CacheEntry> m_profiles = new ConcurrentDictionary<int, CacheEntry>();

        private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

        public static NpcProfileCache Instance { get; } = new NpcProfileCache();

        private NpcProfileCache()
        {
        }

        public NpcDialogProfile Get(int templateId)
        {
            if (templateId <= 0)
                return null;

            var entry = m_profiles.GetOrAdd(templateId, id =>
            {
                var profile = LoadProfile(id);
                // ALWAYS return an entry, even if profile is null (Miss/Not Found)
                // This allows ShouldReload to check (and retry) later if the profile appears in DB
                return new CacheEntry(profile);
            });

            if (ShouldReload(templateId, entry))
            {
                var reloaded = LoadProfile(templateId);
                if (reloaded != null)
                {
                    entry.Profile = reloaded;
                    entry.LastCheckedUtc = DateTime.UtcNow;
                }
            }

            return entry.Profile;
        }

        public void Warmup(IEnumerable<int> templateIds)
        {
            if (templateIds == null)
                return;

            foreach (var id in templateIds)
            {
                Get(id);
            }
        }

        public void Invalidate(int templateId)
        {
            if (templateId <= 0)
                return;

            m_profiles.TryRemove(templateId, out _);
        }

        public void InvalidateAll()
        {
            m_profiles.Clear();
        }

        private NpcDialogProfile LoadProfile(int templateId)
        {
            try
            {
                return ExecuteDb(() =>
                {
                    var db = WorldServer.Instance.DBAccessor.Database;
                    var profile = db.Query<NpcProfileRecord>("SELECT * FROM npc_profiles WHERE TemplateId = @0 LIMIT 1", templateId).FirstOrDefault();
                    if (profile == null)
                        return null;

                    var scenes = db.Query<DialogSceneRecord>("SELECT * FROM dialog_scenes WHERE NpcTemplateId = @0", templateId).ToArray();
                    if (scenes.Length == 0)
                    {
                        var publicationEmpty = FetchLatestPublication(db, profile);
                        return new NpcDialogProfile(profile, scenes, Array.Empty<DialogReplyRecord>(), publicationEmpty);
                    }

                    var sceneIds = scenes.Select(s => s.Id).ToArray();
                    DialogReplyRecord[] replies;
                    if (sceneIds.Length == 0)
                    {
                        replies = Array.Empty<DialogReplyRecord>();
                    }
                    else
                    {
                        var placeholders = string.Join(",", sceneIds.Select((_, index) => "@" + index));
                        var sql = "SELECT * FROM dialog_replies WHERE SceneId IN (" + placeholders + ")";
                        var args = sceneIds.Cast<object>().ToArray();
                        replies = db.Query<DialogReplyRecord>(sql, args).ToArray();
                    }

                    var publication = FetchLatestPublication(db, profile);

                    return new NpcDialogProfile(profile, scenes, replies, publication);
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[NpcProfileCache] Failed to load profile for template {0}", templateId);
                return null;
            }
        }

        private bool ShouldReload(int templateId, CacheEntry entry)
        {
            if (entry == null)
                return false;

            var now = DateTime.UtcNow;
            if (now - entry.LastCheckedUtc < RefreshInterval)
                return false;

            // Update timestamp to prevent spamming checks
            entry.LastCheckedUtc = now;

            // If profile is missing (null), we try to reload it
            if (entry.Profile == null)
                return true;

            try
            {
                var updatedAt = ExecuteDb(() =>
                {
                    var db = WorldServer.Instance.DBAccessor.Database;
                    return db.Query<DateTime?>("SELECT UpdatedAt FROM npc_profiles WHERE TemplateId = @0 LIMIT 1", templateId).FirstOrDefault();
                });

                if (updatedAt.HasValue && updatedAt.Value > entry.Profile.UpdatedAt)
                {
                    Logger.Debug("[NpcProfileCache] Detected newer profile for template {0} (db={1:O}, cached={2:O})", templateId, updatedAt.Value, entry.Profile.UpdatedAt);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[NpcProfileCache] Failed to check UpdatedAt for template {0}", templateId);
            }

            return false;
        }

        private static OverlayPublicationLogRecord FetchLatestPublication(Stump.ORM.Database db, NpcProfileRecord profile)
        {
            if (profile == null)
                return null;

            try
            {
                var profileId = profile.Id != 0 ? profile.Id : profile.TemplateId;
                var publication = db.Query<OverlayPublicationLogRecord>(
                    "SELECT * FROM overlay_publication_log WHERE ProfileId = @0 ORDER BY PublishedAt DESC LIMIT 1",
                    profileId).FirstOrDefault();

                if (publication == null && profileId != profile.TemplateId)
                {
                    publication = db.Query<OverlayPublicationLogRecord>(
                        "SELECT * FROM overlay_publication_log WHERE ProfileId = @0 ORDER BY PublishedAt DESC LIMIT 1",
                        profile.TemplateId).FirstOrDefault();
                }

                return publication;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[NpcProfileCache] Failed to fetch publication metadata for profile template {0}", profile.TemplateId);
                return null;
            }
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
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

                wait.WaitOne();

                if (exception != null)
                    ExceptionDispatchInfo.Capture(exception).Throw();

                return result;
            }
        }
    }
}

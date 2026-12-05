using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using Windit.Json;
using Windit.Logging;

namespace Windit.Services
{
    /// <summary>
    /// Offline cache for JSON payloads (feeds, post detail) in isolated storage.
    /// Entries wrap the raw JSON with a timestamp so stale data can be ignored.
    /// Total size is capped; the oldest entries are dropped first.
    /// </summary>
    public static class CacheService
    {
        public const string CacheDirectory = "cache";
        public const long MaxTotalBytes = 2 * 1024 * 1024;
        public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

        private static string FileNameFor(string key)
        {
            // stable, filesystem-safe name from the cache key
            uint hash = 2166136261;
            for (int i = 0; i < key.Length; i++)
            {
                hash = (hash ^ key[i]) * 16777619;
            }
            return "c_" + hash.ToString("x8") + ".json";
        }

        public static void Save(string key, string json)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(json))
            {
                return;
            }
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.DirectoryExists(CacheDirectory))
                    {
                        store.CreateDirectory(CacheDirectory);
                    }
                    var wrapper = new Dictionary<string, object>();
                    wrapper["t"] = (double)DateTime.UtcNow.Ticks;
                    wrapper["k"] = key;
                    wrapper["b"] = json;
                    using (var writer = new StreamWriter(store.OpenFile(CacheDirectory + "/" + FileNameFor(key), FileMode.Create, FileAccess.Write)))
                    {
                        writer.Write(MiniJson.Serialize(wrapper));
                    }
                    Prune(store);
                }
            }
            catch (Exception ex)
            {
                AppLog.LogException("cache", "save", ex);
            }
        }

        /// <summary>Returns cached JSON when present and fresh, otherwise null.</summary>
        public static string TryLoad(string key)
        {
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    string path = CacheDirectory + "/" + FileNameFor(key);
                    if (!store.FileExists(path))
                    {
                        return null;
                    }
                    string raw;
                    using (var reader = new StreamReader(store.OpenFile(path, FileMode.Open, FileAccess.Read)))
                    {
                        raw = reader.ReadToEnd();
                    }
                    object parsed = MiniJson.Parse(raw);
                    double ticks = J.Num(parsed, "t", 0);
                    var saved = new DateTime((long)ticks, DateTimeKind.Utc);
                    if (DateTime.UtcNow - saved > MaxAge)
                    {
                        AppLog.D("cache", "stale", key);
                        return null;
                    }
                    return J.Str(parsed, "b", null);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void Clear()
        {
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.DirectoryExists(CacheDirectory))
                    {
                        return;
                    }
                    foreach (string name in store.GetFileNames(CacheDirectory + "/*.json"))
                    {
                        store.DeleteFile(CacheDirectory + "/" + name);
                    }
                }
                AppLog.I("cache", "clear", "cache cleared");
            }
            catch (Exception ex)
            {
                AppLog.LogException("cache", "clear", ex);
            }
        }

        public static long TotalBytes()
        {
            long total = 0;
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.DirectoryExists(CacheDirectory))
                    {
                        return 0;
                    }
                    foreach (string name in store.GetFileNames(CacheDirectory + "/*.json"))
                    {
                        using (IsolatedStorageFileStream s = store.OpenFile(CacheDirectory + "/" + name, FileMode.Open, FileAccess.Read))
                        {
                            total += s.Length;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return total;
        }

        private static void Prune(IsolatedStorageFile store)
        {
            try
            {
                string[] names = store.GetFileNames(CacheDirectory + "/*.json");
                long total = 0;
                var all = new List<string>(names);
                for (int i = 0; i < all.Count; i++)
                {
                    using (IsolatedStorageFileStream s = store.OpenFile(CacheDirectory + "/" + all[i], FileMode.Open, FileAccess.Read))
                    {
                        total += s.Length;
                    }
                }
                all.Sort(StringComparer.Ordinal);
                int index = 0;
                while (total > MaxTotalBytes && index < all.Count)
                {
                    using (IsolatedStorageFileStream s = store.OpenFile(CacheDirectory + "/" + all[index], FileMode.Open, FileAccess.Read))
                    {
                        total -= s.Length;
                    }
                    store.DeleteFile(CacheDirectory + "/" + all[index]);
                    index++;
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;

namespace Windit.Logging
{
    public enum LogLevel
    {
        Verbose = 0,
        Debug = 1,
        Info = 2,
        Warn = 3,
        Error = 4,
        Critical = 5
    }

    /// <summary>One structured log record (JSONL line).</summary>
    public sealed class LogEntry
    {
        public DateTime TimestampUtc { get; set; }
        public LogLevel Level { get; set; }
        public string Category { get; set; }
        public string Event { get; set; }
        public string Message { get; set; }
        public string SessionId { get; set; }
        public int Sequence { get; set; }
        public Dictionary<string, object> Data { get; set; }

        public string LevelName
        {
            get { return Level.ToString().ToUpperInvariant(); }
        }

        public string TimestampLocal
        {
            get { return TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff"); }
        }
    }

    /// <summary>
    /// Detailed application logger writing JSON Lines to isolated storage.
    ///
    /// Layout:  log_&lt;yyyyMMdd_HHmmss&gt;_&lt;sessionId&gt;[_pN].jsonl at the store ROOT
    /// (the Windows Phone isolated storage API rejects path separators in file
    /// names). One file per session, rotated when it grows past MaxFileBytes;
    /// old files are pruned to MaxTotalBytes keeping the newest ones.
    ///
    /// Every entry is appended with a short open/write/close cycle, so no file
    /// handle is held between entries and ISETool (or the desktop log reader)
    /// can copy the log while the app is running. Logging never throws.
    /// </summary>
    public static class AppLog
    {
        public const string LogDirectory = "logs";
        public const long MaxFileBytes = 256 * 1024;
        public const long MaxTotalBytes = 4 * 1024 * 1024;

        private static readonly object Gate = new object();
        private static bool _isOpen;
        // set by Close(): after an explicit close, WriteInternal must not
        // silently reopen the session in a phantom new log file (cleared by Open())
        private static bool _explicitlyClosed;
        private static string _currentFile;
        private static int _part = 1;
        private static int _sequence;
        private static long _bytesWritten;
        private static int _openAttempts;
        private static LogLevel _verbosity = LogLevel.Debug;

        public static string SessionId { get; private set; }
        public static bool IsOpen { get { return _isOpen; } }

        /// <summary>Entries below this level are dropped. Wired to SettingsService.</summary>
        public static LogLevel Verbosity
        {
            get { return _verbosity; }
            set { _verbosity = value; }
        }

        /// <summary>Opens the session log file. Call once from App constructor.</summary>
        public static void Open()
        {
            lock (Gate)
            {
                if (_isOpen)
                {
                    return;
                }
                // an explicit Open() re-enables logging after a Close()
                _explicitlyClosed = false;
                try
                {
                    if (SessionId == null)
                    {
                        SessionId = Guid.NewGuid().ToString("N").Substring(0, 8);
                    }
                    // Log files live at the ROOT of the isolated store: on the
                    // Windows Phone runtime both GetFileNames patterns and
                    // OpenFile paths must not contain a directory separator
                    // (they throw IsolatedStorageException).
                    using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                    {
                        PruneOldLogs(store);
                        _part = 1;
                        _currentFile = FileNameForPart(_part);
                        // create the file empty and close it right away: each
                        // entry is appended with its own open/write/close cycle
                        using (store.OpenFile(_currentFile, FileMode.Create, FileAccess.Write))
                        {
                        }
                        _bytesWritten = 0;
                    }
                    _isOpen = true;
                    _openAttempts = 0;
                    // _sequence is NOT reset here: it keeps counting across
                    // reopens of the same SessionId so the (sid, seq) pair stays
                    // unique over all of the session's log files
                    WriteInternal(LogLevel.Info, "app", "session_start",
                        "logging session opened", null);
                }
                catch (Exception ex)
                {
                    _isOpen = false;
                    _openAttempts++;
                    Trace("[AppLog] open failed (attempt " + _openAttempts + "): " + ex);
                }
            }
        }

        /// <summary>Writes the closing entry and marks the session closed.</summary>
        public static void Close(string reason)
        {
            lock (Gate)
            {
                if (!_isOpen)
                {
                    return;
                }
                try
                {
                    WriteInternal(LogLevel.Info, "app", "session_end", reason ?? "closed", null);
                }
                catch (Exception)
                {
                }
                _explicitlyClosed = true;
                _isOpen = false;
            }
        }

        /// <summary>Kept for compatibility: every entry is written straight to
        /// disk, so there is never buffered output to flush.</summary>
        public static void Flush()
        {
        }

        // ------------------------------------------------------------ entry points

        public static void V(string category, string eventName, string message)
        {
            Write(LogLevel.Verbose, category, eventName, message, null);
        }

        public static void D(string category, string eventName, string message)
        {
            Write(LogLevel.Debug, category, eventName, message, null);
        }

        public static void I(string category, string eventName, string message)
        {
            Write(LogLevel.Info, category, eventName, message, null);
        }

        public static void W(string category, string eventName, string message)
        {
            Write(LogLevel.Warn, category, eventName, message, null);
        }

        public static void E(string category, string eventName, string message)
        {
            Write(LogLevel.Error, category, eventName, message, null);
        }

        public static void Write(LogLevel level, string category, string eventName, string message, Dictionary<string, object> data)
        {
            lock (Gate)
            {
                WriteInternal(level, category, eventName, message, data);
            }
        }

        /// <summary>Logs a page navigation with its query string.</summary>
        public static void LogNavigation(string page, string uri)
        {
            Write(LogLevel.Info, "nav", "navigate", page, NewData("uri", uri));
        }

        /// <summary>Logs one HTTP round-trip with timings (status -1 = transport error).</summary>
        public static void LogNetwork(string method, string url, int status, long bytes, long milliseconds)
        {
            Dictionary<string, object> data = NewData("method", method);
            data["url"] = url;
            data["status"] = status;
            data["bytes"] = bytes;
            data["ms"] = milliseconds;
            LogLevel level = status >= 500 || status < 0 ? LogLevel.Error : (status >= 400 ? LogLevel.Warn : LogLevel.Debug);
            Write(level, "net", "http", method + " " + url, data);
        }

        /// <summary>Logs a user action (vote, save, search, ...).</summary>
        public static void LogAction(string action, Dictionary<string, object> data)
        {
            Write(LogLevel.Info, "user", action, action, data);
        }

        /// <summary>Logs an exception with its type and stack trace.</summary>
        public static void LogException(string category, string eventName, Exception ex)
        {
            Dictionary<string, object> data = NewData("type", ex == null ? "unknown" : ex.GetType().FullName);
            data["stack"] = ex == null ? "" : (ex.StackTrace ?? "").Replace("\r", " ").Replace("\n", " | ");
            Write(LogLevel.Error, category, eventName, ex == null ? "unknown error" : ex.Message, data);
        }

        /// <summary>Builds a data dictionary with one key/value (fluent start).</summary>
        public static Dictionary<string, object> NewData(string key, object value)
        {
            var data = new Dictionary<string, object>();
            if (key != null)
            {
                data[key] = value;
            }
            return data;
        }

        // ------------------------------------------------------------ internals

        private static void WriteInternal(LogLevel level, string category, string eventName, string message, Dictionary<string, object> data)
        {
            if (level < _verbosity)
            {
                return;
            }
            if (!_isOpen && !_explicitlyClosed)
            {
                // the store may become available later: retry a few times;
                // never auto-reopen after an explicit Close() - the session_end
                // entry must stay the last word of the session's log
                if (_openAttempts < 20)
                {
                    Open();
                }
            }
            try
            {
                _sequence++;
                var payload = new Dictionary<string, object>();
                payload["ts"] = DateTime.UtcNow.ToString("o");
                payload["lvl"] = level.ToString().ToUpperInvariant();
                payload["cat"] = category ?? "";
                payload["ev"] = eventName ?? "";
                payload["msg"] = message ?? "";
                payload["sid"] = SessionId ?? "";
                payload["seq"] = _sequence;
                if (data != null && data.Count > 0)
                {
                    payload["data"] = data;
                }
                string line = Windit.Json.MiniJson.Serialize(payload);
                Trace("[WinditLog] " + line);   // always visible in the VS output window
                if (!_isOpen)
                {
                    return;
                }
                AppendLine(line);
            }
            catch (Exception ex)
            {
                // logging must never break the app
                Trace("[AppLog] write failed: " + ex);
            }
        }

        /// <summary>Appends one line to the current file with its own
        /// open/write/close cycle and rotates the file when it gets too big.
        /// Keeping no handle open lets ISETool copy the log live.</summary>
        private static void AppendLine(string line)
        {
            using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                using (var writer = new StreamWriter(store.OpenFile(_currentFile, FileMode.Append, FileAccess.Write)))
                {
                    writer.WriteLine(line);
                }
            }
            // count UTF-8 bytes like the writer does: non-ASCII text takes
            // 2-3 bytes per char, so char counts understate the real file size
            // and the rotation threshold would be missed
            _bytesWritten += System.Text.Encoding.UTF8.GetByteCount(line) + 2;
            if (_bytesWritten >= MaxFileBytes)
            {
                RotateIfTooLarge();
            }
        }

        /// <summary>Debug output: the VS output window shows the log stream live.</summary>
        private static void Trace(string message)
        {
            System.Diagnostics.Debug.WriteLine(message);
        }

        private static void RotateIfTooLarge()
        {
            try
            {
                if (_bytesWritten < MaxFileBytes)
                {
                    return;
                }
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    _part++;
                    _currentFile = FileNameForPart(_part);
                    using (store.OpenFile(_currentFile, FileMode.Create, FileAccess.Write))
                    {
                    }
                    _bytesWritten = 0;
                    PruneOldLogs(store);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[AppLog] rotate failed: " + ex);
            }
        }

        private static string FileNameForPart(int part)
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            string name = "log_" + stamp + "_" + (SessionId ?? "session");
            return part <= 1 ? name + ".jsonl" : name + "_p" + part + ".jsonl";
        }

        private static void PruneOldLogs(IsolatedStorageFile store)
        {
            try
            {
                string[] files = store.GetFileNames("log_*.jsonl");   // pattern: no path separators
                var names = new List<string>(files);
                names.Sort(StringComparer.Ordinal); // timestamp in name = chronological order
                long total = 0;
                for (int i = 0; i < names.Count; i++)
                {
                    using (IsolatedStorageFileStream s = store.OpenFile(names[i], FileMode.Open, FileAccess.Read))
                    {
                        total += s.Length;
                    }
                }
                int index = 0;
                while (total > MaxTotalBytes && index < names.Count - 1)
                {
                    using (IsolatedStorageFileStream s = store.OpenFile(names[index], FileMode.Open, FileAccess.Read))
                    {
                        total -= s.Length;
                    }
                    store.DeleteFile(names[index]);
                    index++;
                }
            }
            catch (Exception ex)
            {
                Trace("[AppLog] prune failed: " + ex);
            }
        }
    }

    /// <summary>Reads back log files from isolated storage (used by LogViewerPage).</summary>
    public static class LogStore
    {
        public sealed class LogFileInfo
        {
            public string Name { get; set; }
            public long SizeBytes { get; set; }
            public DateTime LastWriteUtc { get; set; }
            public string DisplayName
            {
                get
                {
                    return Name + "  (" + (SizeBytes / 1024.0).ToString("0.#") + " KB, " +
                           LastWriteUtc.ToLocalTime().ToString("MM-dd HH:mm") + ")";
                }
            }
        }

        /// <summary>File names carry log_yyyyMMdd_HHmmss_...; reuse that stamp
        /// because Silverlight's IsolatedStorageFile exposes no GetLastWriteTime.</summary>
        private static DateTime TimestampFromName(string name)
        {
            try
            {
                if (name.StartsWith("log_") && name.Length > 16)
                {
                    DateTime parsed;
                    string stamp = name.Substring(4, 15); // yyyyMMdd_HHmmss
                    if (DateTime.TryParseExact(stamp, "yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                                               System.Globalization.DateTimeStyles.AssumeUniversal, out parsed))
                    {
                        return parsed;
                    }
                }
            }
            catch (Exception)
            {
            }
            return DateTime.UtcNow;
        }

        public static List<LogFileInfo> GetFiles()
        {
            var result = new List<LogFileInfo>();
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    string[] files = store.GetFileNames("log_*.jsonl");   // flat: no path separators
                    for (int i = 0; i < files.Length; i++)
                    {
                        string path = files[i];
                        var info = new LogFileInfo();
                        info.Name = files[i];
                        using (IsolatedStorageFileStream s = store.OpenFile(path, FileMode.Open, FileAccess.Read))
                        {
                            info.SizeBytes = s.Length;
                        }
                        info.LastWriteUtc = TimestampFromName(files[i]);
                        result.Add(info);
                    }
                }
                result.Sort(delegate(LogFileInfo a, LogFileInfo b)
                {
                    return string.CompareOrdinal(b.Name, a.Name);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[AppLog] LogStore.GetFiles failed: " + ex);
            }
            return result;
        }

        /// <summary>Reads up to maxLines entries from a log file, newest last.</summary>
        public static List<LogEntry> ReadEntries(string fileName, int maxLines)
        {
            var result = new List<LogEntry>();
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    string path = fileName;
                    if (!store.FileExists(path))
                    {
                        return result;
                    }
                    using (var reader = new StreamReader(store.OpenFile(path, FileMode.Open, FileAccess.Read)))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            LogEntry entry = ParseLine(line);
                            if (entry != null)
                            {
                                result.Add(entry);
                            }
                            if (maxLines > 0 && result.Count >= maxLines)
                            {
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[AppLog] LogStore.GetFiles failed: " + ex);
            }
            return result;
        }

        public static LogEntry ParseLine(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return null;
            }
            object parsed = Windit.Json.MiniJson.Parse(line);
            var dict = Windit.Json.J.Obj(parsed);
            if (dict == null)
            {
                return null;
            }
            var entry = new LogEntry();
            string ts = Windit.Json.J.Str(parsed, "ts", null);
            DateTime when;
            if (!string.IsNullOrEmpty(ts) && DateTime.TryParse(ts, null, System.Globalization.DateTimeStyles.RoundtripKind, out when))
            {
                entry.TimestampUtc = when.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(when, DateTimeKind.Utc) : when.ToUniversalTime();
            }
            else
            {
                entry.TimestampUtc = DateTime.UtcNow;
            }
            string level = Windit.Json.J.Str(parsed, "lvl", "INFO");
            switch (level.ToUpperInvariant())
            {
                case "VERBOSE": entry.Level = LogLevel.Verbose; break;
                case "DEBUG": entry.Level = LogLevel.Debug; break;
                case "WARN": entry.Level = LogLevel.Warn; break;
                case "ERROR": entry.Level = LogLevel.Error; break;
                case "CRITICAL": entry.Level = LogLevel.Critical; break;
                default: entry.Level = LogLevel.Info; break;
            }
            entry.Category = Windit.Json.J.Str(parsed, "cat", "");
            entry.Event = Windit.Json.J.Str(parsed, "ev", "");
            entry.Message = Windit.Json.J.Str(parsed, "msg", "");
            entry.SessionId = Windit.Json.J.Str(parsed, "sid", "");
            entry.Sequence = Windit.Json.J.Int(parsed, "seq", 0);
            entry.Data = Windit.Json.J.Obj(Windit.Json.J.Get(parsed, "data"));
            return entry;
        }

        /// <summary>Exports a log file to Pictures\SavedPictures through the XNA
        /// MediaLibrary, so the logs can be pulled over USB (Zune/Explorer)
        /// without ISETool. Returns the saved file name.</summary>
        public static string Export(string fileName)
        {
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    string path = fileName;
                    if (!store.FileExists(path))
                    {
                        return null;
                    }
                    using (IsolatedStorageFileStream s = store.OpenFile(path, FileMode.Open, FileAccess.Read))
                    {
                        // MediaLibrary wraps native media resources: dispose it so
                        // repeated exports do not leak handles, and swallow failures
                        // like the sibling mutators ("logging never throws"),
                        // reporting an error to the caller as null
                        using (var library = new Microsoft.Xna.Framework.Media.MediaLibrary())
                        {
                            string savedName = "winditwp81_" + fileName;
                            library.SavePicture(savedName, s);
                            return savedName;
                        }
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void Delete(string fileName)
        {
            try
            {
                using (IsolatedStorageFile store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    store.DeleteFile(fileName);
                }
            }
            catch (Exception)
            {
            }
        }

        public static void DeleteAll()
        {
            foreach (LogFileInfo info in GetFiles())
            {
                Delete(info.Name);
            }
        }
    }
}